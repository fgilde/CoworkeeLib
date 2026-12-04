using Coworkee.Application;
using Coworkee.BackgroundJobs;
using Coworkee.Contracts.Alerts;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.Alerts;

/// <summary>
/// Checks the due rules every minute, tenant by tenant, under the distributed lock: one instance at a time, a run that overlaps the previous one skips.
/// Changed rules are not checked here, their signals raise them.
/// </summary>
public sealed class AlertJob(CoworkeeDbContext db, TenantJobRunner tenants, IDistributedLock locks, TimeProvider clock, IOptions<AlertOptions> options) : IRecurringJob
{
    public const string Id = "coworkee-alerts";
    public const string Cron = "* * * * *";

    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        await using var held = await locks.AcquireAsync(Id, TimeSpan.Zero, cancellationToken);
        if (held is null)
        {
            return;
        }

        var now = clock.GetUtcNow();
        // ponytail: at most MaxRulesPerRun rules per minute, the longest waiting first; the rest follow at the next runs
        var due = await db.Set<AlertRule>().IgnoreQueryFilters().AsNoTracking()
            .Where(r => r.IsActive && r.Condition != AlertCondition.Changed && (r.NextRunAt == null || r.NextRunAt <= now))
            .OrderBy(r => r.NextRunAt)
            .Take(options.Value.MaxRulesPerRun)
            .Select(r => new { r.Id, r.TenantId })
            .ToListAsync(cancellationToken);
        var byTenant = due.ToLookup(r => r.TenantId);
        await tenants.ForTenantsAsync(byTenant.Select(g => g.Key), async (services, tenantId, ct) =>
        {
            foreach (var id in byTenant[tenantId].Select(r => r.Id))
            {
                // each rule in a unit of work of its own: one that fails leaves the others
                await using var scope = services.GetRequiredService<IServiceScopeFactory>().CreateAsyncScope();
                var scopedDb = scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>();
                if (await scopedDb.Set<AlertRule>().SingleOrDefaultAsync(r => r.Id == id, ct) is { } rule)
                {
                    await scope.ServiceProvider.GetRequiredService<AlertRaiser>().RunAsync(rule, now, ct);
                    await scopedDb.SaveChangesAsync(ct);
                }
            }
        }, cancellationToken);
    }
}
