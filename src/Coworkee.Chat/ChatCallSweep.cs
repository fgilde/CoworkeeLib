using Coworkee.Application;
using Coworkee.BackgroundJobs;
using Coworkee.Core.Security;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Coworkee.Chat;

/// <summary>
/// Every minute compares the running calls with their LiveKit rooms (<see cref="ChatCalls.SyncAsync"/>): people whose window closed or crashed without
/// leaving drop out, who is no member any more or not in the call is disconnected, calls nobody is in any more end. Browsers report join and leave
/// themselves, so this only catches what they could not say. LiveKit out of reach leaves the calls as they are until the next run.
/// </summary>
internal sealed class ChatCallSweep(CoworkeeDbContext db, LiveKit liveKit, IServiceScopeFactory scopes, IDistributedLock locks, IOptions<ChatOptions> options, ILogger<ChatCallSweep> logger)
    : IRecurringJob
{
    public const string Id = "coworkee-chat-call-sweep";

    // ponytail: 8 rooms at a time against one LiveKit server; a bigger number when an app runs thousands of calls at once
    private const int Parallel = 8;

    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        if (!options.Value.Calls.IsConfigured)
        {
            return;
        }

        var running = await db.Set<ChatCall>().IgnoreQueryFilters().AsNoTracking().Where(c => c.EndedAt == null)
            .Select(c => new RunningCall(c.Id, c.TenantId, c.ConversationId, c.StartedBy)).ToListAsync(cancellationToken);
        await System.Threading.Tasks.Parallel.ForEachAsync(running, new ParallelOptions { MaxDegreeOfParallelism = Parallel, CancellationToken = cancellationToken },
            async (call, ct) => await SweepAsync(call, TimeSpan.Zero, ct));
    }

    /// <summary>
    /// Compares one call with its room, under the lock of the chat (<paramref name="wait"/> for it; a join or leave right now: the next run looks again),
    /// so no join or leave falls between reading the room and settling the call.
    /// </summary>
    public async Task SweepAsync(RunningCall call, TimeSpan wait, CancellationToken cancellationToken)
    {
        await using var held = await locks.AcquireAsync(ChatCalls.Lock(call.ConversationId), wait, cancellationToken);
        if (held is null)
        {
            return;
        }

        IReadOnlyList<string> inRoom;
        try
        {
            inRoom = await liveKit.ParticipantsAsync(LiveKit.Room(call.ConversationId), cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(exception, "The room of call {CallId} could not be read from LiveKit", call.Id);
            return;
        }

        // the message and the events of the end go out as from the one who started the call, in his tenant
        using var acting = CurrentUserScope.Begin(new ImpersonatedUser(call.StartedBy, call.TenantId));
        await using var scope = scopes.CreateAsyncScope();
        var scoped = scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>();
        if (await scoped.Set<ChatCall>().SingleOrDefaultAsync(c => c.Id == call.Id && c.EndedAt == null, cancellationToken) is { } tracked
            && await scoped.Set<ChatConversation>().SingleOrDefaultAsync(c => c.Id == call.ConversationId, cancellationToken) is { } conversation)
        {
            await scope.ServiceProvider.GetRequiredService<ChatCalls>().SyncAsync(tracked, conversation, inRoom, cancellationToken);
        }
    }
}

internal sealed record RunningCall(Guid Id, Guid TenantId, Guid ConversationId, Guid StartedBy);
