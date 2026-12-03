using System.Security.Cryptography;
using System.Text;
using Coworkee.Core.Security;
using Coworkee.Infrastructure.Outbox;
using Coworkee.Infrastructure.Persistence;
using Coworkee.OData;
using Coworkee.Realtime.Watch;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Coworkee.Webhooks;

/// <summary>
/// Rows another system writes (sets watched with AddRealtimeWatch) become webhook events from what the watch already reads: one outbox message per
/// changed row and organisation with an endpoint that wants it. A watched set an endpoint wants is read while no page follows it.
/// </summary>
internal sealed partial class WebhookWatchListener(
    WebhookEntities entities, ODataEntityRegistry registry, IServiceScopeFactory scopes, TimeProvider clock, ILogger<WebhookWatchListener> logger)
    : IRealtimeWatchListener
{
    // ponytail: the active endpoints of all organisations, read again after this; per-change invalidation when endpoints come and go every second
    private static readonly TimeSpan Fresh = TimeSpan.FromSeconds(15);

    private (DateTimeOffset At, IReadOnlyList<(Guid TenantId, List<string> Events)> Endpoints)? _active;

    public async ValueTask<bool> WantsAsync(Type entityType, CancellationToken cancellationToken)
    {
        if (!entities.Watched.Contains(entityType) || !entities.Types.Contains(entityType))
        {
            return false;
        }

        var set = registry.Find(entityType)!.EntitySet;
        var types = new[] { WebhookNames.EventType(set, WebhookNames.Created), WebhookNames.EventType(set, WebhookNames.Updated) };
        return (await ActiveAsync(cancellationToken)).Any(e => types.Any(type => WebhookSubscription.Wants(e.Events, type)));
    }

    public async Task ChangedAsync(Type entityType, IReadOnlyList<RealtimeWatchChange> changes, CancellationToken cancellationToken)
    {
        if (!entities.Watched.Contains(entityType) || !entities.Types.Contains(entityType))
        {
            return;
        }

        var set = registry.Find(entityType)!.EntitySet;
        var active = await ActiveAsync(cancellationToken);
        var system = new ImpersonatedUser(null, null);
        var messages = new List<OutboxMessage>();
        foreach (var change in changes)
        {
            var type = WebhookNames.EventType(set, change.Action);
            // a row of every organisation (a set without TenantId) goes to each organisation with an endpoint for it; their owners' rights decide the rest
            var tenants = active.Where(e => (change.TenantId is null || e.TenantId == change.TenantId) && WebhookSubscription.Wants(e.Events, type)).Select(e => e.TenantId).Distinct();
            messages.AddRange(tenants.Select(tenant => WebhookOutbox.Message(new WebhookEntityChanged(set, change.Id, change.Action), tenant, system, clock, id: EventId(set, change, tenant))));
        }

        if (messages.Count > 0)
        {
            await WriteAsync(messages, cancellationToken);
        }
    }

    // several instances watch the same set and find the same change: the same id, so it is written once (the relay sends each event once per endpoint)
    private static Guid? EventId(string set, RealtimeWatchChange change, Guid tenant) =>
        change.ChangedAt is { } at ? new Guid(SHA256.HashData(Encoding.UTF8.GetBytes($"{set}|{change.Id}|{at.UtcTicks}|{tenant}"))[..16]) : null;

    private async Task WriteAsync(List<OutboxMessage> messages, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>();
        var ids = messages.Select(m => m.Id).ToList();
        var written = await db.Set<OutboxMessage>().Where(m => ids.Contains(m.Id)).Select(m => m.Id).ToListAsync(cancellationToken);
        db.Set<OutboxMessage>().AddRange(messages.Where(m => !written.Contains(m.Id)));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
        {
            // another instance wrote some of them in the meantime: those are there, the others are written one by one
            LogRace(exception);
            db.ChangeTracker.Clear();
            foreach (var message in messages.Where(m => !written.Contains(m.Id)))
            {
                try
                {
                    db.Add(message);
                    await db.SaveChangesAsync(cancellationToken);
                }
                catch (DbUpdateException)
                {
                    db.ChangeTracker.Clear();
                }
            }
        }
    }

    private async Task<IReadOnlyList<(Guid TenantId, List<string> Events)>> ActiveAsync(CancellationToken cancellationToken)
    {
        if (_active is { } cached && clock.GetUtcNow() - cached.At < Fresh)
        {
            return cached.Endpoints;
        }

        await using var scope = scopes.CreateAsyncScope();
        var rows = await scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>().Set<WebhookSubscription>().IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.IsActive).Select(s => new { s.TenantId, s.Events }).ToListAsync(cancellationToken);
        var endpoints = rows.Select(r => (r.TenantId, r.Events)).ToList();
        _active = (clock.GetUtcNow(), endpoints);
        return endpoints;
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "Webhook events of watched rows were written by another instance too")]
    private partial void LogRace(Exception exception);
}
