using System.Text.Json;
using Coworkee.BackgroundJobs;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Core.Security;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.DynamicEntities.Schemas;
using Coworkee.Infrastructure.Changes;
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

internal sealed partial class RecomputeQueue(
    CoworkeeDbContext db, DynamicRuntime runtime, IBackgroundJobs jobs, ICurrentUser user, TimeProvider clock, QueuedAfterCommit afterCommit, ILogger<RecomputeQueue> logger)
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

    /// <summary>
    /// A job that computes the records under one owner, in the user's tenant: added to the save under way (no save here) and queued after its
    /// commit; none when one for the owner, or for the whole schema, waits already.
    /// </summary>
    public async Task QueueOwnerAsync(string key, Guid ownerId, CancellationToken cancellationToken)
    {
        var args = JsonSerializer.Serialize(new RecomputeArgs(ownerId));
        bool Covers(DynamicSchemaJob j) => j.Kind == DynamicSchemaJobKind.Recompute && j.SchemaKey == key && j.Status == DynamicSchemaJobStatus.Queued && (j.Args == null || j.Args == args);
        if (db.ChangeTracker.Entries<DynamicSchemaJob>().Any(e => e.State == EntityState.Added && Covers(e.Entity))
            || await db.Set<DynamicSchemaJob>().AsNoTracking().AnyAsync(j => j.Kind == DynamicSchemaJobKind.Recompute && j.SchemaKey == key
                && j.Status == DynamicSchemaJobStatus.Queued && (j.Args == null || j.Args == args), cancellationToken))
        {
            return;
        }

        var job = new DynamicSchemaJob
        {
            Kind = DynamicSchemaJobKind.Recompute,
            SchemaKey = key,
            Args = args,
            UserId = user.UserId ?? Guid.Empty,
            TenantId = user.TenantId,
            CreatedAt = clock.GetUtcNow(),
        };
        db.Add(job);
        afterCommit.Add(job.Id);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The job {JobId} on the records of a schema could not be queued; it is queued again later.")]
    private partial void LogNotQueued(Exception exception, Guid jobId);
}

/// <summary>What a <see cref="DynamicSchemaJobKind.Recompute"/> job works on: the records under <paramref name="OwnerId"/>; no args: the whole schema.</summary>
internal sealed record RecomputeArgs(Guid OwnerId);

/// <summary>Jobs added to a save that are queued once it is committed (none when it fails): the job reads its row.</summary>
internal sealed partial class QueuedAfterCommit(IBackgroundJobs jobs, ILogger<QueuedAfterCommit> logger) : IEntityChangeSink
{
    private readonly List<Guid> _jobs = [];

    public void Add(Guid id) => _jobs.Add(id);

    public void Saving(Microsoft.EntityFrameworkCore.DbContext context, IReadOnlyList<EntityChangeEntry> changes)
    {
    }

    public Task CommittedAsync(CancellationToken cancellationToken)
    {
        foreach (var id in _jobs)
        {
            try
            {
                jobs.Enqueue<DynamicSchemaJobRunner, Guid>(id);
            }
            catch (Exception exception)
            {
                // the row stays queued and the sweep queues it again
                LogNotQueued(exception, id);
            }
        }

        _jobs.Clear();
        return Task.CompletedTask;
    }

    public void Discarded() => _jobs.Clear();

    [LoggerMessage(Level = LogLevel.Warning, Message = "The job {JobId} on the records of a schema could not be queued; it is queued again later.")]
    private partial void LogNotQueued(Exception exception, Guid jobId);
}
