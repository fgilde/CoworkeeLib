using Coworkee.Application;
using Coworkee.BackgroundJobs;
using Coworkee.Contracts.Alerts;
using Coworkee.Core.Security;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Coworkee.Alerts;

/// <summary>
/// Checks the due rules every minute, tenant by tenant (active tenants only), under the distributed lock: one instance at a time, a run that overlaps the
/// previous one skips. Each rule runs in a unit of work of its own under its own lock (also taken by <c>Check now</c>); one that fails records why and waits
/// longer before its next check, the others go on. Changed rules are not checked here, their signals raise them; their quiet alerts end here.
/// </summary>
public sealed partial class AlertJob(
    CoworkeeDbContext db, TenantJobRunner tenants, ITenantDirectory directory, IDistributedLock locks, TimeProvider clock, IOptions<AlertOptions> options, ILogger<AlertJob> logger)
    : IRecurringJob
{
    public const string Id = "coworkee-alerts";
    public const string Cron = "* * * * *";

    /// <summary>The lock a check of one rule holds, by the job and by <c>Check now</c>.</summary>
    public static string RuleLock(Guid ruleId) => $"{Id}:{ruleId}";

    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        await using var held = await locks.AcquireAsync(Id, TimeSpan.Zero, cancellationToken);
        if (held is null)
        {
            return;
        }

        var now = clock.GetUtcNow();
        var active = (await directory.GetActiveTenantIdsAsync(cancellationToken)).ToList();
        await ClearQuietAsync(active, now, cancellationToken);

        // ponytail: at most MaxRulesPerRun rules per minute, the longest waiting first; the rest follow at the next runs
        var due = await db.Set<AlertRule>().IgnoreQueryFilters().AsNoTracking()
            .Where(r => r.IsActive && r.Condition != AlertCondition.Changed && active.Contains(r.TenantId) && (r.State.NextRunAt == null || r.State.NextRunAt <= now))
            .OrderBy(r => r.State.NextRunAt)
            .Take(options.Value.MaxRulesPerRun)
            .Select(r => new { r.Id, r.TenantId })
            .ToListAsync(cancellationToken);
        var byTenant = due.ToLookup(r => r.TenantId);
        await tenants.ForTenantsAsync(byTenant.Select(g => g.Key), async (services, tenantId, ct) =>
        {
            foreach (var id in byTenant[tenantId].Select(r => r.Id))
            {
                await RunAsync(services, id, now, ct);
            }
        }, cancellationToken);
    }

    private async Task RunAsync(IServiceProvider services, Guid id, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var held = await locks.AcquireAsync(RuleLock(id), TimeSpan.Zero, cancellationToken);
        if (held is null)
        {
            // Check now runs it at this moment
            return;
        }

        try
        {
            await using var scope = services.GetRequiredService<IServiceScopeFactory>().CreateAsyncScope();
            var scopedDb = scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>();
            if (await scopedDb.Set<AlertRule>().Include(r => r.State).SingleOrDefaultAsync(r => r.Id == id, cancellationToken) is { } rule)
            {
                await scope.ServiceProvider.GetRequiredService<AlertRaiser>().RunAsync(rule, now, cancellationToken);
                await scopedDb.SaveChangesAsync(cancellationToken);
            }
        }
        catch (DbUpdateConcurrencyException)
        {
            // saved again while it ran: the saved schedule stays, the rule runs at its next minute with what was saved
            LogEdited(id);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            LogFailed(exception, id);
            await FailAsync(services, id, exception, now, cancellationToken);
        }
    }

    // in a fresh unit of work: the failed one may hold anything
    private async Task FailAsync(IServiceProvider services, Guid id, Exception exception, DateTimeOffset now, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = services.GetRequiredService<IServiceScopeFactory>().CreateAsyncScope();
            var scopedDb = scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>();
            if (await scopedDb.Set<AlertRule>().Include(r => r.State).SingleOrDefaultAsync(r => r.Id == id, cancellationToken) is { } rule)
            {
                rule.State.Failed($"The check failed: {exception.Message}", rule.IntervalMinutes, now);
                await scopedDb.SaveChangesAsync(cancellationToken);
            }
        }
        catch (Exception again) when (again is not OperationCanceledException)
        {
            LogNotRecorded(again, id);
        }
    }

    /// <summary>Changed alerts nobody acknowledged and whose row did not change again for <see cref="AlertOptions.ChangedClearAfter"/> end.</summary>
    private async Task ClearQuietAsync(List<Guid> active, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (options.Value.ChangedClearAfter is not { } quiet || quiet <= TimeSpan.Zero)
        {
            return;
        }

        var before = now - quiet;
        var due = await db.Set<AlertOccurrence>().IgnoreQueryFilters().AsNoTracking()
            .Where(o => o.ClearedAt == null && o.LastChangeAt <= before && active.Contains(o.TenantId))
            .Join(db.Set<AlertRule>().IgnoreQueryFilters().Where(r => r.Condition == AlertCondition.Changed), o => o.RuleId, r => r.Id, (o, r) => new { o.Id, o.TenantId })
            .Take(500)
            .ToListAsync(cancellationToken);
        var byTenant = due.ToLookup(o => o.TenantId, o => o.Id);
        await tenants.ForTenantsAsync(byTenant.Select(g => g.Key), async (services, tenantId, ct) =>
        {
            var ids = byTenant[tenantId].ToList();
            var scopedDb = services.GetRequiredService<CoworkeeDbContext>();
            var occurrences = await scopedDb.Set<AlertOccurrence>().Where(o => ids.Contains(o.Id) && o.ClearedAt == null).ToListAsync(ct);
            var ruleIds = occurrences.Select(o => o.RuleId).Distinct().ToList();
            var rules = await scopedDb.Set<AlertRule>().Where(r => ruleIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id, ct);
            foreach (var occurrence in occurrences)
            {
                occurrence.Clear(rules[occurrence.RuleId], now);
            }

            await scopedDb.SaveChangesAsync(ct);
        }, cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Alert rule {RuleId} failed; its next check waits longer")]
    private partial void LogFailed(Exception exception, Guid ruleId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Alert rule {RuleId} was saved while it ran; it runs again at its next minute")]
    private partial void LogEdited(Guid ruleId);

    [LoggerMessage(Level = LogLevel.Error, Message = "The failure of alert rule {RuleId} could not be recorded")]
    private partial void LogNotRecorded(Exception exception, Guid ruleId);
}
