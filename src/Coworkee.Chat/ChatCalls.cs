using System.Globalization;
using Coworkee.BackgroundJobs;
using Coworkee.Contracts.Chat;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Notifications;
using Coworkee.Realtime.Status;
using Coworkee.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Coworkee.Chat;

/// <summary>
/// The state of the calls: who is in the call of a chat, as the browsers report it (join, leave, decline) and <see cref="ChatCallSweep"/> corrects it
/// from LiveKit's room. Every change saves at once and goes to all members as <see cref="ChatEvents.Call"/>; the end posts the call's message.
/// Who is out of the call by the server's account (left, declined, no member, the call ended) is disconnected from the room too: a token stays valid
/// until it expires. A call that rings ends as missed when nobody answered within <see cref="ChatCallOptions.RingTimeout"/> (<see cref="ChatCallRingTimeout"/>,
/// the sweep as fallback); it does not ring for members who do not want to be disturbed. Callers hold <see cref="Lock"/> of the chat.
/// </summary>
internal sealed class ChatCalls(
    CoworkeeDbContext db, ChatViews views, ChatBroadcast broadcast, ChatMessageHandlers messages, LiveKit liveKit, IServiceProvider services, TimeProvider clock,
    IOptions<ChatOptions> options, ILogger<ChatCalls> logger)
{
    /// <summary>Held across all instances while the call of a chat changes.</summary>
    public static string Lock(Guid conversationId) => $"coworkee:chat:call:{conversationId:N}";

    /// <summary>LiveKit is configured and the setting leaves calls on.</summary>
    public async Task<bool> AvailableAsync(CancellationToken cancellationToken) =>
        options.Value.Calls.IsConfigured && (services.GetService<ISettingProvider>() is not { } settings || await settings.GetAsync<bool>(ChatSettings.CallsEnabled, cancellationToken));

    public Task<ChatCall?> RunningAsync(Guid conversationId, CancellationToken cancellationToken) =>
        db.Set<ChatCall>().SingleOrDefaultAsync(c => c.ConversationId == conversationId && c.EndedAt == null, cancellationToken);

    /// <summary>
    /// Puts <paramref name="userId"/> into the running call of the chat, or starts one with him. A direct call to someone who does not want to be
    /// disturbed ends at once as missed (the call returned has ended, its <see cref="ChatCallParticipant.Busy"/> names him).
    /// </summary>
    public async Task<ChatCall> JoinAsync(ChatConversation conversation, Guid userId, bool video, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var call = await RunningAsync(conversation.Id, cancellationToken);
        var starts = call is null;
        if (call is null)
        {
            call = new ChatCall { TenantId = conversation.TenantId, ConversationId = conversation.Id, StartedBy = userId, StartedAt = now, Video = video };
            db.Add(call);
        }

        var participant = await ParticipantAsync(call, userId, cancellationToken);
        (participant.JoinedAt, participant.LeftAt, participant.DeclinedAt) = (now, null, null);
        if (userId != call.StartedBy)
        {
            call.AnsweredAt ??= now;
        }

        var busy = starts && Rings(conversation) ? await BusyAsync(call, conversation, cancellationToken) : 0;
        await db.SaveChangesAsync(cancellationToken);
        if (busy > 0 && !conversation.IsGroup)
        {
            await EndAsync(call, conversation, cancellationToken);
            return call;
        }

        await PublishAsync(call, conversation, cancellationToken);
        if (starts && Rings(conversation))
        {
            ScheduleRingTimeout(call);
        }

        return call;
    }

    /// <summary>Ends a call that rang for <see cref="ChatCallOptions.RingTimeout"/> without an answer, as missed; true when it did.</summary>
    public async Task<bool> RingOutAsync(ChatCall call, ChatConversation conversation, CancellationToken cancellationToken)
    {
        if (call.EndedAt is not null || call.AnsweredAt is not null || !Rings(conversation) || clock.GetUtcNow() - call.StartedAt < options.Value.Calls.RingTimeout)
        {
            return false;
        }

        await EndAsync(call, conversation, cancellationToken);
        return true;
    }

    // the members who chose a status that does not want to be disturbed: no ring for them
    private async Task<int> BusyAsync(ChatCall call, ChatConversation conversation, CancellationToken cancellationToken)
    {
        if (services.GetService<UserPresence>() is not { } presence)
        {
            return 0;
        }

        var others = (await views.MemberIdsAsync(conversation.Id, cancellationToken)).Where(id => id != call.StartedBy).ToList();
        var busy = await presence.DoNotDisturbAsync(others, cancellationToken);
        db.AddRange(busy.Select(id => new ChatCallParticipant { TenantId = call.TenantId, CallId = call.Id, UserId = id, Busy = true }));
        return busy.Count;
    }

    // the job ends it on time, whichever instance runs it and whether the caller's window is still open; the sweep is the fallback
    private void ScheduleRingTimeout(ChatCall call)
    {
        if (services.GetService<IBackgroundJobs>() is not { } jobs)
        {
            return;
        }

        try
        {
            jobs.Schedule<ChatCallRingTimeout, ChatCallRingTimeoutArgs>(new ChatCallRingTimeoutArgs(call.Id, call.ConversationId), options.Value.Calls.RingTimeout);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "The ring timeout of call {CallId} could not be scheduled; the sweep ends it", call.Id);
        }
    }

    /// <summary>Takes people out of the call and its room; the call ends when nobody is left.</summary>
    public async Task LeaveAsync(ChatCall call, ChatConversation conversation, IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        foreach (var participant in await db.Set<ChatCallParticipant>().Where(p => p.CallId == call.Id && userIds.Contains(p.UserId) && p.JoinedAt != null && p.LeftAt == null)
                     .ToListAsync(cancellationToken))
        {
            participant.LeftAt = now;
        }

        await db.SaveChangesAsync(cancellationToken);
        await DisconnectAsync(conversation.Id, userIds.Select(id => id.ToString()), cancellationToken);
        await SettleAsync(call, conversation, cancellationToken);
    }

    /// <summary>
    /// <paramref name="userId"/> declines the ring: his other windows stop ringing. In a direct chat that ends the call (a missed call), unless he was in it
    /// before; in a group the others may still answer.
    /// </summary>
    public async Task DeclineAsync(ChatCall call, ChatConversation conversation, Guid userId, CancellationToken cancellationToken)
    {
        var participant = await ParticipantAsync(call, userId, cancellationToken);
        if (participant.InCall)
        {
            return;
        }

        participant.DeclinedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken);
        await DisconnectAsync(conversation.Id, [userId.ToString()], cancellationToken);
        if (!conversation.IsGroup && call.AnsweredAt is null)
        {
            await EndAsync(call, conversation, cancellationToken);
            return;
        }

        await PublishAsync(call, conversation, cancellationToken);
    }

    /// <summary>
    /// Compares the call with LiveKit's room: who is gone without saying so (a closed window, a crash) leaves once the join grace is over, who is no member
    /// of the chat any more leaves. Only who is in the call by the server's account may stay in the room: anyone else there (left, declined, removed, never
    /// joined) is disconnected, never taken back into the call; a reload rejoins through <see cref="JoinAsync"/>. A call with nobody in it ends.
    /// </summary>
    public async Task SyncAsync(ChatCall call, ChatConversation conversation, IReadOnlyCollection<string> inRoom, CancellationToken cancellationToken)
    {
        if (await RingOutAsync(call, conversation, cancellationToken))
        {
            return;
        }

        var now = clock.GetUtcNow();
        var settled = now - options.Value.Calls.JoinGrace;
        var members = (await views.MemberIdsAsync(conversation.Id, cancellationToken)).ToHashSet();
        var staying = new HashSet<string>();
        var changed = false;
        foreach (var participant in await db.Set<ChatCallParticipant>().Where(p => p.CallId == call.Id && p.JoinedAt != null && p.LeftAt == null).ToListAsync(cancellationToken))
        {
            var identity = participant.UserId.ToString();
            if (!members.Contains(participant.UserId) || (!inRoom.Contains(identity) && participant.JoinedAt < settled))
            {
                participant.LeftAt = now;
                changed = true;
            }
            else
            {
                staying.Add(identity);
            }
        }

        if (changed)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        await DisconnectAsync(conversation.Id, inRoom.Where(identity => !staying.Contains(identity)), cancellationToken);
        if (changed || call.StartedAt < settled)
        {
            await SettleAsync(call, conversation, cancellationToken, publish: changed);
        }
    }

    // LiveKit out of reach: the sweep disconnects them at its next run
    private async Task DisconnectAsync(Guid conversationId, IEnumerable<string> identities, CancellationToken cancellationToken)
    {
        foreach (var identity in identities)
        {
            try
            {
                await liveKit.RemoveAsync(LiveKit.Room(conversationId), identity, cancellationToken);
            }
            catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning(exception, "Participant {Identity} could not be removed from the room of chat {ConversationId}", identity, conversationId);
            }
        }
    }

    // ends a call nobody is in any more (one just started waits for its first connection), else tells the members who is in it now
    private async Task SettleAsync(ChatCall call, ChatConversation conversation, CancellationToken cancellationToken, bool publish = true)
    {
        // a direct call ends when one of the two hangs up after it was answered, like a phone call; any other when the last one left
        var inCall = await db.Set<ChatCallParticipant>().CountAsync(p => p.CallId == call.Id && p.JoinedAt != null && p.LeftAt == null, cancellationToken);
        if (inCall == 0 || (!conversation.IsGroup && call.AnsweredAt is not null && inCall < 2))
        {
            await EndAsync(call, conversation, cancellationToken);
        }
        else if (publish)
        {
            await PublishAsync(call, conversation, cancellationToken);
        }
    }

    /// <summary>
    /// Ends the call: its message in the chat (missed, or over with the duration), the end to every member, a notice of a missed call to those rung who
    /// did not decline.
    /// </summary>
    public async Task EndAsync(ChatCall call, ChatConversation conversation, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        call.EndedAt = now;
        foreach (var participant in await db.Set<ChatCallParticipant>().Where(p => p.CallId == call.Id && p.JoinedAt != null && p.LeftAt == null).ToListAsync(cancellationToken))
        {
            participant.LeftAt = now;
        }

        var summary = Summary(call);
        await messages.PostCallAsync(conversation, call, summary.Missed ? "Missed call" : $"Call ended ({Duration(summary.Duration)})", cancellationToken);
        await PublishAsync(call, conversation, cancellationToken);
        // nobody stays in the room of a call that is over
        try
        {
            await liveKit.DeleteRoomAsync(LiveKit.Room(conversation.Id), cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(exception, "The room of chat {ConversationId} could not be closed", conversation.Id);
        }

        if (summary.Missed && Rings(conversation) && services.GetService<INotifier>() is { } notifier)
        {
            var declined = await db.Set<ChatCallParticipant>().Where(p => p.CallId == call.Id && p.DeclinedAt != null).Select(p => p.UserId).ToListAsync(cancellationToken);
            var rung = (await views.MemberIdsAsync(conversation.Id, cancellationToken)).Where(id => id != call.StartedBy && !declined.Contains(id)).ToList();
            var caller = (await views.NamesAsync([call.StartedBy], cancellationToken)).GetValueOrDefault(call.StartedBy, string.Empty);
            await notifier.NotifyLocalizedAsync(rung, ChatNotificationTypes.MissedCall, "Missed call from {0}", "{1}", [caller, conversation.IsGroup ? conversation.Name ?? string.Empty : caller],
                $"/chat?c={conversation.Id}", cancellationToken);
            // saved here like every change of a call: the sweep and the ring timeout run outside a request, nothing saves after them
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    public async Task<ChatCallDto> ToDtoAsync(ChatCall call, ChatConversation conversation, CancellationToken cancellationToken) =>
        ToDto(call, await db.Set<ChatCallParticipant>().AsNoTracking().Where(p => p.CallId == call.Id).ToListAsync(cancellationToken), Rings(conversation));

    // also to members who hid the chat: a call rings there too
    private async Task PublishAsync(ChatCall call, ChatConversation conversation, CancellationToken cancellationToken) =>
        await broadcast.SendAsync(await views.MemberIdsAsync(conversation.Id, cancellationToken), ChatEvents.Call, await ToDtoAsync(call, conversation, cancellationToken), cancellationToken);

    private async Task<ChatCallParticipant> ParticipantAsync(ChatCall call, Guid userId, CancellationToken cancellationToken)
    {
        if (db.Entry(call).State != EntityState.Added
            && await db.Set<ChatCallParticipant>().SingleOrDefaultAsync(p => p.CallId == call.Id && p.UserId == userId, cancellationToken) is { } existing)
        {
            return existing;
        }

        var participant = new ChatCallParticipant { TenantId = call.TenantId, CallId = call.Id, UserId = userId };
        db.Add(participant);
        return participant;
    }

    /// <summary>Only direct and free group chats ring; the chat of a group (possibly thousands of people) shows the running call.</summary>
    public static bool Rings(ChatConversation conversation) => conversation.GroupId is null;

    public static ChatCallDto ToDto(ChatCall call, IEnumerable<ChatCallParticipant> participants, bool rings)
    {
        var list = participants.ToList();
        return new ChatCallDto(call.Id, call.ConversationId, call.StartedBy, call.StartedAt, call.Video,
            [.. list.Where(p => p.InCall).OrderBy(p => p.JoinedAt).Select(p => p.UserId)], [.. list.Where(p => p.DeclinedAt is not null && !p.InCall).Select(p => p.UserId)], rings, call.EndedAt,
            [.. list.Where(p => p.Busy && !p.InCall).Select(p => p.UserId)], call.AnsweredAt is not null);
    }

    public static ChatCallMessageDto Summary(ChatCall call) =>
        new(call.Id, call.AnsweredAt is null, (call.EndedAt ?? call.StartedAt) - call.StartedAt, call.Video);

    public static string Duration(TimeSpan duration) =>
        duration.TotalHours >= 1
            ? duration.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture)
            : duration.ToString(@"m\:ss", CultureInfo.InvariantCulture);
}
