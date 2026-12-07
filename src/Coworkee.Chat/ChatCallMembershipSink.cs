using Coworkee.Identity.Domain;
using Coworkee.Infrastructure.Changes;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Coworkee.Chat;

/// <summary>
/// Someone who leaves a group leaves the chat of the group, and with it a call running there: after the commit the calls he is in are compared with
/// their rooms at once (<see cref="ChatCallSweep.SweepAsync"/>), which takes him out and disconnects him, instead of at the sweep's next run.
/// </summary>
internal sealed class ChatCallMembershipSink(IServiceScopeFactory scopes, IOptions<ChatOptions> options, ILogger<ChatCallMembershipSink> logger) : IEntityChangeSink
{
    private static readonly TimeSpan LockWait = TimeSpan.FromSeconds(10);

    private readonly HashSet<Guid> _leaving = [];

    public void Saving(DbContext context, IReadOnlyList<EntityChangeEntry> changes)
    {
        if (!options.Value.Calls.IsConfigured)
        {
            return;
        }

        foreach (var entry in context.ChangeTracker.Entries<UserGroupMember>().Where(e => e.State == EntityState.Deleted))
        {
            _leaving.Add(entry.Entity.UserId);
        }
    }

    public async Task CommittedAsync(CancellationToken cancellationToken)
    {
        if (_leaving.Count == 0)
        {
            return;
        }

        var leaving = _leaving.ToList();
        _leaving.Clear();
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>();
            // only chats of groups follow group memberships; a running call with one of them in it
            var calls = await db.Set<ChatCall>().IgnoreQueryFilters().AsNoTracking()
                .Where(c => c.EndedAt == null && db.Set<ChatConversation>().IgnoreQueryFilters().Any(v => v.Id == c.ConversationId && v.GroupId != null)
                    && db.Set<ChatCallParticipant>().IgnoreQueryFilters().Any(p => p.CallId == c.Id && leaving.Contains(p.UserId) && p.JoinedAt != null && p.LeftAt == null))
                .Select(c => new RunningCall(c.Id, c.TenantId, c.ConversationId, c.StartedBy)).ToListAsync(cancellationToken);
            var sweep = scope.ServiceProvider.GetRequiredService<ChatCallSweep>();
            foreach (var call in calls)
            {
                await sweep.SweepAsync(call, LockWait, cancellationToken);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // the group change is stored: the sweep takes them out at its next run
            logger.LogWarning(exception, "The calls of people who left a group could not be checked");
        }
    }

    public void Discarded() => _leaving.Clear();
}
