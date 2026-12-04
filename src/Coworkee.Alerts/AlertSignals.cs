using System.Text.Json;
using Coworkee.BackgroundJobs;
using Coworkee.Contracts.Alerts;
using Coworkee.Core.Security;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Coworkee.Alerts;

/// <summary>
/// Feeds the Changed condition. The library calls it for every change of an entity of the app's DbContext that a Changed rule watches (a background job
/// after the commit); apps call it for rows another system writes, e.g. from a message of that system with the old and the new value.
/// </summary>
public interface IAlertSignals
{
    /// <summary>
    /// A property of a row changed. Every active Changed rule of the set and property checks it: of the current tenant, or of every active tenant when there
    /// is none (a job, a message handler). Rows are read as the rule's owner, recipients are told only of rows they read.
    /// </summary>
    /// <param name="entityType">The entity set ("Shipments") or the entity type's name ("Shipment").</param>
    /// <param name="oldValue">Read as the property's type: dates, numbers, enums or text; ISO text and JSON values are accepted.</param>
    /// <exception cref="AggregateException">A rule could not be checked: call again (an alert that was raised is not raised twice).</exception>
    Task ChangedAsync(string entityType, Guid id, string property, object? oldValue, object? newValue, CancellationToken cancellationToken = default);
}

internal sealed partial class AlertSignals(
    AlertEntities entities, AlertWatches watches, TenantJobRunner tenants, ITenantDirectory directory, ICurrentUser currentUser, TimeProvider clock,
    ILogger<AlertSignals> logger) : IAlertSignals
{
    public async Task ChangedAsync(string entityType, Guid id, string property, object? oldValue, object? newValue, CancellationToken cancellationToken = default)
    {
        if (entities.Find(entityType) is not { } set)
        {
            return;
        }

        var tenant = currentUser.TenantId;
        var active = (await directory.GetActiveTenantIdsAsync(cancellationToken)).ToHashSet();
        var rules = (await watches.GetAsync(cancellationToken)).Watches
            .Where(w => w.EntitySet == set.EntitySet && string.Equals(w.Property, property, StringComparison.OrdinalIgnoreCase) && (tenant is null || w.TenantId == tenant)
                && active.Contains(w.TenantId))
            .ToLookup(w => w.TenantId, w => w.RuleId);
        if (rules.Count == 0)
        {
            return;
        }

        var now = clock.GetUtcNow();
        var errors = new List<Exception>();
        var failed = await tenants.ForTenantsAsync(rules.Select(r => r.Key), async (services, tenantId, ct) =>
        {
            foreach (var ruleId in rules[tenantId])
            {
                try
                {
                    await SignalAsync(services, ruleId, id, oldValue, newValue, now, ct);
                }
                catch (Exception exception) when (exception is not OperationCanceledException || !ct.IsCancellationRequested)
                {
                    // the other rules still get the change
                    LogFailed(exception, ruleId, id);
                    errors.Add(exception);
                }
            }
        }, cancellationToken);

        // the caller (the background job, an app's message handler) tries again; alerts already raised stay single through the unique index
        if (errors.Count > 0 || failed.Count > 0)
        {
            throw new AggregateException($"The change of {set.EntitySet} {id} could not be checked by every alert rule.", errors);
        }
    }

    private async Task SignalAsync(IServiceProvider services, Guid ruleId, Guid id, object? oldValue, object? newValue, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var scope = services.GetRequiredService<IServiceScopeFactory>().CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>();
        if (await db.Set<AlertRule>().Include(r => r.State).SingleOrDefaultAsync(r => r.Id == ruleId && r.IsActive && r.Condition == AlertCondition.Changed, cancellationToken) is not { } rule)
        {
            return;
        }

        await scope.ServiceProvider.GetRequiredService<AlertRaiser>().SignalAsync(rule, id, oldValue, newValue, now, cancellationToken);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
        {
            if (!await OpenElsewhereAsync(services, ruleId, id, cancellationToken))
            {
                throw;
            }

            // the same change reached another instance first: its alert is there (one open alert per rule and row)
            LogRace(exception, ruleId, id);
        }
    }

    // whether the failed save met the open alert another instance wrote: anything else is a real failure
    private static async Task<bool> OpenElsewhereAsync(IServiceProvider services, Guid ruleId, Guid id, CancellationToken cancellationToken)
    {
        await using var scope = services.GetRequiredService<IServiceScopeFactory>().CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>().Set<AlertOccurrence>()
            .AnyAsync(o => o.RuleId == ruleId && o.EntityId == id && o.ClearedAt == null, cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "Alert rule {RuleId} found row {EntityId} open already")]
    private partial void LogRace(Exception exception, Guid ruleId, Guid entityId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Alert rule {RuleId} could not check the change of row {EntityId}")]
    private partial void LogFailed(Exception exception, Guid ruleId, Guid entityId);
}

/// <summary>Arguments of <see cref="AlertSignalJob"/>: old and new value as JSON text (job arguments are stored as JSON of their own).</summary>
public sealed record AlertSignalArgs(string EntitySet, Guid EntityId, string Property, string? OldJson, string? NewJson);

/// <summary>
/// Checks a change of the app's own rows against the Changed rules, outside the outbox batch and its transaction: the outbox only queues this job. A failure
/// is retried by the job server.
/// </summary>
public sealed class AlertSignalJob(IAlertSignals signals) : IBackgroundJob<AlertSignalArgs>
{
    public Task ExecuteAsync(AlertSignalArgs args, CancellationToken cancellationToken) =>
        signals.ChangedAsync(args.EntitySet, args.EntityId, args.Property, Parse(args.OldJson), Parse(args.NewJson), cancellationToken);

    private static JsonElement? Parse(string? json) => json is null ? null : JsonDocument.Parse(json).RootElement.Clone();
}
