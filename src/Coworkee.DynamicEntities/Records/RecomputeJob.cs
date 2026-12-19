using System.Reflection;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Core.Security;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.DynamicEntities.Records;

/// <summary>
/// The work of a <see cref="DynamicSchemaJobKind.Recompute"/> job: the formulas of every record of the schema are computed again, tenant by tenant
/// (all of them), as their tenant, in batches by key. A record whose formulas give the same keeps its row; a changed one is saved
/// like any change (audit trail, realtime); one whose formula fails keeps its values and counts as failed, and so does one someone saved meanwhile.
/// </summary>
// ponytail: owners whose formulas take children(...) of this schema are not computed again with it: their next save or their own recompute
internal sealed class RecomputeJob(IServiceScopeFactory scopes, DynamicRuntime runtime, CoworkeeDbContext db)
{
    public async Task RunAsync(DynamicSchemaJob job, CancellationToken cancellationToken)
    {
        (job.Processed, job.Failed, job.Total) = (0, 0, 0);
        if (runtime.Current.ByKey(job.SchemaKey) is not { } set)
        {
            return;
        }

        List<Guid> tenants;
        await using (var scope = scopes.CreateAsyncScope())
        {
            // the job's tenant is where it was started and is followed: the lists and constants it follows are the installation's
            tenants = await Generic<List<Guid>>(nameof(TenantsAsync), set.ClrType, scope.ServiceProvider.DbContextFor(set.ClrType), cancellationToken);
        }

        foreach (var tenant in tenants)
        {
            using var actor = CurrentUserScope.Begin(new ImpersonatedUser(job.UserId == Guid.Empty ? null : job.UserId, tenant));
            Guid? last = null;
            while (true)
            {
                // a scope per batch: what it read is forgotten after it
                await using var scope = scopes.CreateAsyncScope();
                var context = scope.ServiceProvider.DbContextFor(set.ClrType);
                var formulas = scope.ServiceProvider.GetRequiredService<RecordFormulas>();
                var handlers = scope.ServiceProvider.GetRequiredService<RecordHandlers>();
                var batch = await Generic<List<DynamicRecord>>(nameof(BatchAsync), set.ClrType, context, last, cancellationToken);
                var failed = 0;
                foreach (var record in batch)
                {
                    last = record.Id;
                    var problems = new List<DynamicProblemDto>();
                    if (await formulas.RecomputeAsync(set, record, problems, cancellationToken) && set.Schema.DisplayTemplate is { Length: > 0 } template)
                    {
                        record.Display = await handlers.DisplayAsync(set, record, RecordHandlers.Version(set, record), template, cancellationToken);
                    }

                    failed += problems.Count > 0 ? 1 : 0;
                }

                try
                {
                    await context.SaveChangesAsync(cancellationToken);
                }
                catch (DbUpdateConcurrencyException)
                {
                    // ponytail: a batch in which someone saved a record meanwhile is left as it is (each record saved by itself if that is common)
                    failed = batch.Count;
                }

                (job.Processed, job.Failed) = (job.Processed + batch.Count - failed, job.Failed + failed);
                job.Total = job.Processed + job.Failed;
                // the progress the schema editor follows; also how the job learns that its row is gone
                await db.SaveChangesAsync(cancellationToken);
                if (batch.Count < RaiseJob.BatchSize)
                {
                    break;
                }
            }
        }
    }

    private static Task<TResult> Generic<TResult>(string method, Type type, params object?[] arguments) =>
        (Task<TResult>)typeof(RecomputeJob).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Static)!.MakeGenericMethod(type).Invoke(null, arguments)!;

    // every tenant that has records of the schema that are not deleted
    private static Task<List<Guid>> TenantsAsync<T>(DbContext context, CancellationToken cancellationToken)
        where T : DynamicRecord =>
        context.Set<T>().IgnoreQueryFilters().Where(r => !r.IsDeleted).Select(r => r.TenantId).Distinct().ToListAsync(cancellationToken);

    // of the tenant the job acts as (the filters of the context), by key
    private static async Task<List<DynamicRecord>> BatchAsync<T>(DbContext context, Guid? after, CancellationToken cancellationToken)
        where T : DynamicRecord
    {
        var rows = context.Set<T>().AsTracking();
        return [.. await (after is { } last ? rows.Where(r => r.Id.CompareTo(last) > 0) : rows).OrderBy(r => r.Id).Take(RaiseJob.BatchSize).ToListAsync(cancellationToken)];
    }
}
