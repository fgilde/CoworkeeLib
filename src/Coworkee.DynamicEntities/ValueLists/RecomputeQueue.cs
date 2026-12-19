using Coworkee.BackgroundJobs;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Core.Security;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.DynamicEntities.Schemas;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Coworkee.DynamicEntities.ValueLists;

/// <summary>
/// Queues a <see cref="DynamicSchemaJobKind.Recompute"/> job per published schema, on the records of every tenant, unless one is queued already (it will
/// read the change too). The row is saved here, with what the caller changed, before the queue gets the job (as the raise does); a job the queue
/// lost is queued again by the sweep.
/// </summary>
internal sealed partial class RecomputeQueue(CoworkeeDbContext db, DynamicRuntime runtime, IBackgroundJobs jobs, ICurrentUser user, TimeProvider clock, ILogger<RecomputeQueue> logger)
{
    /// <returns>The jobs queued now.</returns>
    public async Task<IReadOnlyList<Guid>> QueueAsync(IEnumerable<string> keys, CancellationToken cancellationToken)
    {
        var wanted = keys.Where(key => runtime.Current.ByKey(key) is not null).Distinct(StringComparer.Ordinal).ToList();
        if (wanted.Count == 0)
        {
            return [];
        }

        var queued = await db.Set<DynamicSchemaJob>().AsNoTracking()
            .Where(j => j.Kind == DynamicSchemaJobKind.Recompute && j.Status == DynamicSchemaJobStatus.Queued && wanted.Contains(j.SchemaKey)).Select(j => j.SchemaKey).ToListAsync(cancellationToken);
        var added = wanted.Except(queued).Select(key => new DynamicSchemaJob
        {
            Kind = DynamicSchemaJobKind.Recompute,
            SchemaKey = key,
            UserId = user.UserId ?? Guid.Empty,
            CreatedAt = clock.GetUtcNow(),
        }).ToList();
        db.AddRange(added);
        await db.SaveChangesAsync(cancellationToken);
        foreach (var job in added)
        {
            try
            {
                jobs.Enqueue<DynamicSchemaJobRunner, Guid>(job.Id);
            }
            catch (Exception exception)
            {
                // the row stays queued and the sweep queues it again
                LogNotQueued(exception, job.Id);
            }
        }

        return [.. added.Select(j => j.Id)];
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The job {JobId} on the records of a schema could not be queued; it is queued again later.")]
    private partial void LogNotQueued(Exception exception, Guid jobId);
}
