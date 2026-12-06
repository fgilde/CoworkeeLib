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
/// leaving drop out, calls nobody is in any more end. Browsers report join and leave themselves, so this only catches what they could not say.
/// LiveKit out of reach leaves the calls as they are until the next run.
/// </summary>
internal sealed class ChatCallSweep(CoworkeeDbContext db, LiveKit liveKit, IServiceScopeFactory scopes, IDistributedLock locks, IOptions<ChatOptions> options, ILogger<ChatCallSweep> logger)
    : IRecurringJob
{
    public const string Id = "coworkee-chat-call-sweep";

    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        if (!options.Value.Calls.IsConfigured)
        {
            return;
        }

        var running = await db.Set<ChatCall>().IgnoreQueryFilters().AsNoTracking().Where(c => c.EndedAt == null)
            .Select(c => new { c.Id, c.TenantId, c.ConversationId, c.StartedBy }).ToListAsync(cancellationToken);
        foreach (var call in running)
        {
            IReadOnlyList<string> inRoom;
            try
            {
                inRoom = await liveKit.ParticipantsAsync(LiveKit.Room(call.ConversationId), cancellationToken);
            }
            catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning(exception, "The room of call {CallId} could not be read from LiveKit", call.Id);
                continue;
            }

            // a join or leave of the call right now: the next run looks again
            await using var held = await locks.AcquireAsync(ChatCalls.Lock(call.ConversationId), TimeSpan.Zero, cancellationToken);
            if (held is null)
            {
                continue;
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
}
