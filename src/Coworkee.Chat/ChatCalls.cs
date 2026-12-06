using System.Globalization;
using Coworkee.Contracts.Chat;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Notifications;
using Coworkee.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.Chat;

/// <summary>
/// The state of the calls: who is in the call of a chat, as the browsers report it (join, leave, decline) and <see cref="ChatCallSweep"/> corrects it
/// from LiveKit's room. Every change saves at once and goes to all members as <see cref="ChatEvents.Call"/>; the end posts the call's message.
/// Callers hold <see cref="Lock"/> of the chat.
/// </summary>
internal sealed class ChatCalls(
    CoworkeeDbContext db, ChatViews views, ChatBroadcast broadcast, ChatMessageHandlers messages, IServiceProvider services, TimeProvider clock, IOptions<ChatOptions> options)
{
    /// <summary>Held across all instances while the call of a chat changes.</summary>
    public static string Lock(Guid conversationId) => $"coworkee:chat:call:{conversationId:N}";

    /// <summary>LiveKit is configured and the setting leaves calls on.</summary>
    public async Task<bool> AvailableAsync(CancellationToken cancellationToken) =>
        options.Value.Calls.IsConfigured && (services.GetService<ISettingProvider>() is not { } settings || await settings.GetAsync<bool>(ChatSettings.CallsEnabled, cancellationToken));

    public Task<ChatCall?> RunningAsync(Guid conversationId, CancellationToken cancellationToken) =>
        db.Set<ChatCall>().SingleOrDefaultAsync(c => c.ConversationId == conversationId && c.EndedAt == null, cancellationToken);

    /// <summary>Puts <paramref name="userId"/> into the running call of the chat, or starts one with him.</summary>
    public async Task<ChatCall> JoinAsync(ChatConversation conversation, Guid userId, bool video, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var call = await RunningAsync(conversation.Id, cancellationToken);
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

        await db.SaveChangesAsync(cancellationToken);
        await PublishAsync(call, conversation, cancellationToken);
        return call;
    }

    /// <summary>Takes people out of the call; the call ends when nobody is left.</summary>
    public async Task LeaveAsync(ChatCall call, ChatConversation conversation, IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        foreach (var participant in await db.Set<ChatCallParticipant>().Where(p => p.CallId == call.Id && userIds.Contains(p.UserId) && p.JoinedAt != null && p.LeftAt == null)
                     .ToListAsync(cancellationToken))
        {
            participant.LeftAt = now;
        }

        await db.SaveChangesAsync(cancellationToken);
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
        if (!conversation.IsGroup && call.AnsweredAt is null)
        {
            await EndAsync(call, conversation, cancellationToken);
            return;
        }

        await PublishAsync(call, conversation, cancellationToken);
    }

    /// <summary>
    /// Takes LiveKit's room as the truth: who is gone without saying so (a closed window, a crash) leaves once the join grace is over, who is there
    /// counts as in the call again. A call with nobody in it ends.
    /// </summary>
    public async Task SyncAsync(ChatCall call, ChatConversation conversation, IReadOnlyCollection<string> inRoom, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var settled = now - options.Value.Calls.JoinGrace;
        var changed = false;
        foreach (var participant in await db.Set<ChatCallParticipant>().Where(p => p.CallId == call.Id && p.JoinedAt != null).ToListAsync(cancellationToken))
        {
            var there = inRoom.Contains(participant.UserId.ToString());
            if (participant.InCall && !there && participant.JoinedAt < settled)
            {
                participant.LeftAt = now;
                changed = true;
            }
            else if (!participant.InCall && there)
            {
                (participant.JoinedAt, participant.LeftAt) = (now, null);
                changed = true;
            }
        }

        if (changed)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        if (changed || call.StartedAt < settled)
        {
            await SettleAsync(call, conversation, cancellationToken, publish: changed);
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
        if (summary.Missed && Rings(conversation) && services.GetService<INotifier>() is { } notifier)
        {
            var declined = await db.Set<ChatCallParticipant>().Where(p => p.CallId == call.Id && p.DeclinedAt != null).Select(p => p.UserId).ToListAsync(cancellationToken);
            var rung = (await views.MemberIdsAsync(conversation.Id, cancellationToken)).Where(id => id != call.StartedBy && !declined.Contains(id)).ToList();
            var caller = (await views.NamesAsync([call.StartedBy], cancellationToken)).GetValueOrDefault(call.StartedBy, string.Empty);
            await notifier.NotifyLocalizedAsync(rung, ChatNotificationTypes.MissedCall, "Missed call from {0}", "{1}", [caller, conversation.IsGroup ? conversation.Name ?? string.Empty : caller],
                $"/chat?c={conversation.Id}", cancellationToken);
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
            [.. list.Where(p => p.InCall).OrderBy(p => p.JoinedAt).Select(p => p.UserId)], [.. list.Where(p => p.DeclinedAt is not null && !p.InCall).Select(p => p.UserId)], rings, call.EndedAt);
    }

    public static ChatCallMessageDto Summary(ChatCall call) =>
        new(call.Id, call.AnsweredAt is null, (call.EndedAt ?? call.StartedAt) - call.StartedAt, call.Video);

    public static string Duration(TimeSpan duration) =>
        duration.TotalHours >= 1
            ? duration.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture)
            : duration.ToString(@"m\:ss", CultureInfo.InvariantCulture);
}
