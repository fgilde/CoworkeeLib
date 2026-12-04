using Coworkee.BackgroundJobs;
using Coworkee.Contracts.Alerts;
using Coworkee.Core.Security;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Coworkee.Alerts;

/// <summary>
/// Feeds the Changed condition. The library calls it for every change of an entity of the app's DbContext that a Changed rule watches (after the commit,
/// through the outbox); apps call it for rows another system writes, e.g. from a message of that system with the old and the new value.
/// </summary>
public interface IAlertSignals
{
    /// <summary>
    /// A property of a row changed. Every active Changed rule of the set and property checks it: of the current tenant, or of every tenant when there is
    /// none (a job, a message handler). Rows are read as the rule's owner, recipients are told only of rows they read.
    /// </summary>
    /// <param name="entityType">The entity set ("Shipments") or the entity type's name ("Shipment").</param>
    /// <param name="oldValue">Dates, numbers or text; ISO text and JSON values are read as dates and numbers.</param>
    Task ChangedAsync(string entityType, Guid id, string property, object? oldValue, object? newValue, CancellationToken cancellationToken = default);
}

internal sealed partial class AlertSignals(
    AlertEntities entities, AlertWatches watches, TenantJobRunner tenants, ICurrentUser currentUser, TimeProvider clock, ILogger<AlertSignals> logger) : IAlertSignals
{
    public async Task ChangedAsync(string entityType, Guid id, string property, object? oldValue, object? newValue, CancellationToken cancellationToken = default)
    {
        if (entities.Find(entityType) is not { } set)
        {
            return;
        }

        var tenant = currentUser.TenantId;
        var rules = (await watches.GetAsync(cancellationToken)).Watches
            .Where(w => w.EntitySet == set.EntitySet && string.Equals(w.Property, property, StringComparison.OrdinalIgnoreCase) && (tenant is null || w.TenantId == tenant))
            .ToLookup(w => w.TenantId, w => w.RuleId);
        if (rules.Count == 0)
        {
            return;
        }

        var now = clock.GetUtcNow();
        await tenants.ForTenantsAsync(rules.Select(r => r.Key), async (services, tenantId, ct) =>
        {
            foreach (var ruleId in rules[tenantId])
            {
                await using var scope = services.GetRequiredService<IServiceScopeFactory>().CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>();
                if (await db.Set<AlertRule>().SingleOrDefaultAsync(r => r.Id == ruleId && r.IsActive && r.Condition == AlertCondition.Changed, ct) is not { } rule)
                {
                    continue;
                }

                await scope.ServiceProvider.GetRequiredService<AlertRaiser>().SignalAsync(rule, id, oldValue, newValue, now, ct);
                try
                {
                    await db.SaveChangesAsync(ct);
                }
                catch (DbUpdateException exception)
                {
                    // the same change reached another instance first: its alert is there (one open alert per rule and row)
                    LogRace(exception, rule.Id, id);
                }
            }
        }, cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "Alert rule {RuleId} found row {EntityId} open already")]
    private partial void LogRace(Exception exception, Guid ruleId, Guid entityId);
}
