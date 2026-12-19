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
internal sealed class RecomputeSchemaHandler(RecomputeQueue queue, DynamicRuntime runtime) : Coworkee.Application.Messaging.IHandler<RecomputeSchemaCommand, Coworkee.Core.Results.Result<Guid>>
{
    public async Task<Coworkee.Core.Results.Result<Guid>> HandleAsync(RecomputeSchemaCommand command, CancellationToken cancellationToken) =>
        runtime.Current.ByKey(command.Key) is null
            ? SchemaStore.NotFound
            : (await queue.QueueAsync([command.Key], cancellationToken))[command.Key];
}

internal sealed partial class RecomputeQueue(CoworkeeDbContext db, DynamicRuntime runtime, IBackgroundJobs jobs, ICurrentUser user, TimeProvider clock, ILogger<RecomputeQueue> logger)
{
    /// <returns>Per schema its queued job: the one that waited already, or the new one.</returns>
    public async Task<IReadOnlyDictionary<string, Guid>> QueueAsync(IEnumerable<string> keys, CancellationToken cancellationToken)
    {
        var wanted = keys.Where(key => runtime.Current.ByKey(key) is not null).Distinct(StringComparer.Ordinal).ToList();
        if (wanted.Count == 0)
        {
            return new Dictionary<string, Guid>();
        }

        var queued = (await db.Set<DynamicSchemaJob>().AsNoTracking()
                .Where(j => j.Kind == DynamicSchemaJobKind.Recompute && j.Status == DynamicSchemaJobStatus.Queued && wanted.Contains(j.SchemaKey))
                .Select(j => new { j.SchemaKey, j.Id }).ToListAsync(cancellationToken))
            .GroupBy(j => j.SchemaKey).ToDictionary(g => g.Key, g => g.First().Id, StringComparer.Ordinal);
        var added = wanted.Except(queued.Keys).Select(key => new DynamicSchemaJob
        {
            Kind = DynamicSchemaJobKind.Recompute,
            SchemaKey = key,
            UserId = user.UserId ?? Guid.Empty,
            // where it is listed and followed; it runs on the records of every tenant (lists and constants are the installation's)
            TenantId = user.TenantId,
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

        foreach (var job in added)
        {
            queued[job.SchemaKey] = job.Id;
        }

        return queued;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The job {JobId} on the records of a schema could not be queued; it is queued again later.")]
    private partial void LogNotQueued(Exception exception, Guid jobId);
}
