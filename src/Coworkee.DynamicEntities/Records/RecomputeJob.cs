using System.Reflection;
using System.Text.Json;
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
/// like any change (audit trail, realtime), its display rendered again; one whose formula fails keeps its values and counts as failed. A batch
/// in which someone saved a record meanwhile is computed once more; only a second conflict counts it as failed.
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

        // the records under one owner, in the tenant of the save that queued it; else every record of every tenant
        var owner = job.Args is { } args ? JsonSerializer.Deserialize<ValueLists.RecomputeArgs>(args)?.OwnerId : null;
        List<Guid> tenants;
        if (owner is not null)
        {
            // queued by a save without a tenant (a host user): the tenant of the records under the owner
            await using var scope = scopes.CreateAsyncScope();
            tenants = job.TenantId is { } own
                ? [own]
                : await Generic<List<Guid>>(nameof(OwnerTenantsAsync), set.ClrType, scope.ServiceProvider.DbContextFor(set.ClrType), owner.Value, cancellationToken);
        }
        else
        {
            await using var scope = scopes.CreateAsyncScope();
            // the job's tenant is where it was started and is followed: the lists and constants it follows are the installation's
            tenants = await Generic<List<Guid>>(nameof(TenantsAsync), set.ClrType, scope.ServiceProvider.DbContextFor(set.ClrType), cancellationToken);
        }

        foreach (var tenant in tenants)
        {
            // the audit entries of other tenants name no user of this one
            using var actor = CurrentUserScope.Begin(new ImpersonatedUser(job.UserId == Guid.Empty || tenant != job.TenantId ? null : job.UserId, tenant));
            Guid? last = null;
            while (true)
            {
                // a batch someone saved a record of meanwhile is computed once more from what is stored then; a second conflict counts it as failed
                var (count, failed, end) = await BatchOrNullAsync(set, owner, last, cancellationToken) ?? await BatchOrNullAsync(set, owner, last, cancellationToken)
                    ?? await SkippedAsync(set, owner, last, cancellationToken);
                last = end;
                (job.Processed, job.Failed) = (job.Processed + count - failed, job.Failed + failed);
                job.Total = job.Processed + job.Failed;
                // the progress the schema editor follows; also how the job learns that its row is gone
                await db.SaveChangesAsync(cancellationToken);
                if (count < RaiseJob.BatchSize)
                {
                    break;
                }
            }
        }
    }

    // one batch in a scope of its own (what it read is forgotten after it): the records, how many failed, the last key; null on a concurrency conflict
    private async Task<(int Count, int Failed, Guid? Last)?> BatchOrNullAsync(DynamicSetModel set, Guid? owner, Guid? after, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.DbContextFor(set.ClrType);
        var formulas = scope.ServiceProvider.GetRequiredService<RecordFormulas>();
        var handlers = scope.ServiceProvider.GetRequiredService<RecordHandlers>();
        var batch = await Generic<List<DynamicRecord>>(nameof(BatchAsync), set.ClrType, context, owner, after, cancellationToken);
        var failed = 0;
        foreach (var record in batch)
        {
            var problems = new List<DynamicProblemDto>();
            try
            {
                await formulas.RecomputeAsync(set, record, problems, cancellationToken);
                // the display follows the values, and the labels of the list values it names (a renamed value), also when a formula failed
                if (set.Schema.DisplayTemplate is { Length: > 0 } template
                    && await handlers.DisplayAsync(set, record, RecordHandlers.Version(set, record), template, cancellationToken) is var display && display != record.Display)
                {
                    record.Display = display;
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // one record that cannot be computed (a value past what the engine takes) leaves the others to be computed; it keeps its values
                problems.Add(RecordValidation.Problem(RecordValidation.FormulaError, string.Empty));
                var entry = context.Entry(record);
                entry.CurrentValues.SetValues(entry.OriginalValues);
                entry.State = EntityState.Unchanged;
            }

            failed += problems.Count > 0 ? 1 : 0;
        }

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return null;
        }

        return (batch.Count, failed, batch.Count > 0 ? batch[^1].Id : after);
    }

    // a batch that met a conflict twice: counted as failed, the job goes on after it
    private async Task<(int Count, int Failed, Guid? Last)> SkippedAsync(DynamicSetModel set, Guid? owner, Guid? after, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var batch = await Generic<List<DynamicRecord>>(nameof(BatchAsync), set.ClrType, scope.ServiceProvider.DbContextFor(set.ClrType), owner, after, cancellationToken);
        return (batch.Count, batch.Count, batch.Count > 0 ? batch[^1].Id : after);
    }

    private static Task<TResult> Generic<TResult>(string method, Type type, params object?[] arguments) =>
        (Task<TResult>)typeof(RecomputeJob).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Static)!.MakeGenericMethod(type).Invoke(null, arguments)!;

    // every tenant that has records of the schema that are not deleted
    private static Task<List<Guid>> TenantsAsync<T>(DbContext context, CancellationToken cancellationToken)
        where T : DynamicRecord =>
        context.Set<T>().IgnoreQueryFilters().Where(r => !r.IsDeleted).Select(r => r.TenantId).Distinct().ToListAsync(cancellationToken);

    private static Task<List<Guid>> OwnerTenantsAsync<T>(DbContext context, Guid owner, CancellationToken cancellationToken)
        where T : DynamicRecord =>
        context.Set<T>().IgnoreQueryFilters().Where(r => r.OwnerId == owner && !r.IsDeleted).Select(r => r.TenantId).Distinct().ToListAsync(cancellationToken);

    // of the tenant the job acts as (the filters of the context), by key
    private static async Task<List<DynamicRecord>> BatchAsync<T>(DbContext context, Guid? owner, Guid? after, CancellationToken cancellationToken)
        where T : DynamicRecord
    {
        var rows = context.Set<T>().AsTracking().Where(r => owner == null || r.OwnerId == owner);
        return [.. await (after is { } last ? rows.Where(r => r.Id.CompareTo(last) > 0) : rows).OrderBy(r => r.Id).Take(RaiseJob.BatchSize).ToListAsync(cancellationToken)];
    }
}
