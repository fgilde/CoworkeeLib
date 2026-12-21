using System.Globalization;
using System.Text.Json;
using Coworkee.BackgroundJobs;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Contracts.Realtime;
using Coworkee.Core.Security;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Persistence;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.Infrastructure.Auditing;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Realtime;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Coworkee.DynamicEntities.Schemas;

/// <summary>
/// Runs a queued job on the records of a schema: the values of the properties that got a new type are converted into their new columns, or a
/// record and what belongs to it is raised to a newer version (<see cref="Records.RaiseJob"/>), in no
/// transaction (every record is written on its own and the job can run again). Bulk work: the audit trail gets one entry for the job
/// and the clients one message to load the records again, none per record. It throws only when the host stops: the row is queued again then.
/// A row that says it is running for longer than <see cref="StaleAfter"/> was left by a host that died: it is run again.
/// </summary>
internal sealed partial class DynamicSchemaJobRunner(
    IServiceProvider services, CoworkeeDbContext db, DynamicDdl ddl, DynamicRuntime runtime, IRealtimePublisher realtime, TimeProvider clock, ILogger<DynamicSchemaJobRunner> logger)
    : IBackgroundJob<Guid>
{
    // ponytail: a conversion that takes longer than this gets a second runner from the sweep (the same values, the progress of the last one to
    // save); a time the runner renews with every batch when tables are that large
    internal static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(30);

    public async Task ExecuteAsync(Guid id, CancellationToken cancellationToken)
    {
        // no row: it was erased with its user's data
        if (await db.Set<DynamicSchemaJob>().SingleOrDefaultAsync(j => j.Id == id, cancellationToken) is not { Kind: DynamicSchemaJobKind.Convert or DynamicSchemaJobKind.Raise or DynamicSchemaJobKind.Recompute or DynamicSchemaJobKind.Delete } job
            || !(job.Status == DynamicSchemaJobStatus.Queued || (job.Status == DynamicSchemaJobStatus.Running && job.StartedAt < clock.GetUtcNow() - StaleAfter)))
        {
            return;
        }

        try
        {
            // a run that goes on after another one counts again what does not convert
            (job.Status, job.StartedAt, job.Failed) = (DynamicSchemaJobStatus.Running, clock.GetUtcNow(), 0);
            await db.SaveChangesAsync(cancellationToken);
            await runtime.EnsureCurrentAsync(cancellationToken);
            var convert = job.Kind == DynamicSchemaJobKind.Convert;
            if (job.Kind == DynamicSchemaJobKind.Delete)
            {
                // the row of the job is saved with what goes; it stays to be followed, the audit entry says the rest
                var deleted = await services.GetRequiredService<SchemaDeletion>().RunAsync(job, cancellationToken);
                Track(job);
                (job.Status, job.FinishedAt, job.Message) = deleted.IsSuccess
                    ? (DynamicSchemaJobStatus.Completed, clock.GetUtcNow(), null)
                    : (DynamicSchemaJobStatus.Failed, clock.GetUtcNow(), deleted.Error!.Message);
                await db.SaveChangesAsync(CancellationToken.None);
                return;
            }

            if (job.Kind == DynamicSchemaJobKind.Recompute)
            {
                // the records are saved one by one through the context: their audit entries and messages are their own
                await new Records.RecomputeJob(services.GetRequiredService<IServiceScopeFactory>(), runtime, db).RunAsync(job, cancellationToken);
                (job.Status, job.FinishedAt) = (DynamicSchemaJobStatus.Completed, clock.GetUtcNow());
                await db.SaveChangesAsync(CancellationToken.None);
                return;
            }

            IReadOnlyCollection<string> changed = convert ? [job.SchemaKey] : await new Records.RaiseJob(services, runtime, db, clock).RunAsync(job, cancellationToken);
            foreach (var conversion in convert ? JsonSerializer.Deserialize<List<DynamicConversion>>(job.Args ?? "[]", DynamicDefinitionJson.Options) ?? [] : [])
            {
                var done = await ddl.ConvertAsync(runtime.Current, job.SchemaKey, conversion, cancellationToken);
                (job.Processed, job.Failed) = (job.Processed + done.Converted, job.Failed + done.Unconvertible);
                job.Total = job.Processed + job.Failed;
                // also how the job learns that its row is gone
                await db.SaveChangesAsync(cancellationToken);
            }

            (job.Status, job.FinishedAt) = (DynamicSchemaJobStatus.Completed, clock.GetUtcNow());
            if (convert)
            {
                db.Add(new AuditEntry
                {
                    TenantId = job.TenantId,
                    EntityType = nameof(DynamicSchema),
                    EntityId = (await db.Set<DynamicSchema>().AsNoTracking().Where(s => s.Key == job.SchemaKey).Select(s => (Guid?)s.Id).SingleOrDefaultAsync(cancellationToken))?.ToString() ?? job.SchemaKey,
                    Action = AuditAction.Updated,
                    ActorId = job.UserId == Guid.Empty ? null : job.UserId,
                    OccurredAt = clock.GetUtcNow(),
                    Reason = "Values converted after a property got a new type.",
                    Changes =
                    [
                        new AuditChange { Property = "ConvertedRecords", NewValue = job.Processed.ToString(CultureInfo.InvariantCulture) },
                        new AuditChange { Property = "NotConvertedRecords", NewValue = job.Failed.ToString(CultureInfo.InvariantCulture) },
                    ],
                });
            }

            await db.SaveChangesAsync(CancellationToken.None);

            // one message for a whole set, to the tenant the job was started in; after a conversion the others load again on the signal every tenant gets
            foreach (var key in changed)
            {
                await realtime.PublishAsync(job.TenantId, RealtimeTopics.Type(key), RealtimeEventTypes.EntityChanged,
                    new EntityChangedPayload(key, string.Empty, EntityChangedPayload.Updated, []), CancellationToken.None);
            }

            // and to the page of the raised record: it, or what is under it, changed
            if (!convert && changed.Count > 0 && JsonSerializer.Deserialize<Records.RaiseJobArgs>(job.Args ?? "null") is { } raised)
            {
                await realtime.PublishAsync(job.TenantId, RealtimeTopics.Entity(job.SchemaKey, raised.RecordId), RealtimeEventTypes.EntityChanged,
                    new EntityChangedPayload(job.SchemaKey, raised.RecordId.ToString(), EntityChangedPayload.Updated, []), CancellationToken.None);
            }

            if (convert)
            {
                await realtime.PublishAsync(null, DynamicEntitiesTopics.Schemas, RealtimeEventTypes.Signal, new object(), CancellationToken.None);
            }
        }
        catch (DbUpdateConcurrencyException)
        {
            // the row was erased or changed by someone else meanwhile: nothing is left to report to. What was converted stays converted
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            LogFailed(exception, id);
            Track(job);
            (job.Status, job.FinishedAt) = (DynamicSchemaJobStatus.Failed, clock.GetUtcNow());
            // what failed may name values of records: into the log only
            job.Message = job.Kind switch
            {
                DynamicSchemaJobKind.Raise => "Raising the version failed unexpectedly. What was raised stays.",
                DynamicSchemaJobKind.Recompute => "Computing the formulas again failed unexpectedly. What was computed stays.",
                DynamicSchemaJobKind.Delete => "Deleting the schema failed unexpectedly. Nothing was deleted.",
                _ => "The conversion failed unexpectedly. What was converted stays.",
            };
            try
            {
                await db.SaveChangesAsync(CancellationToken.None);
            }
            catch (DbUpdateException)
            {
                // the row is gone too
            }
        }
        catch (OperationCanceledException)
        {
            // the host stops: the row waits again, for the job server's own retry or for the sweep. What was converted stays, the rest follows
            (job.Status, job.StartedAt) = (DynamicSchemaJobStatus.Queued, null);
            try
            {
                await db.SaveChangesAsync(CancellationToken.None);
            }
            catch (DbUpdateException)
            {
                // the row is gone
            }

            throw;
        }
    }

    // a transaction of the tables that failed clears the context: the row of the job is followed again to save how it ended
    private void Track(DynamicSchemaJob job)
    {
        if (db.Entry(job).State == EntityState.Detached)
        {
            db.Attach(job);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The job {JobId} on the records of a schema failed.")]
    private partial void LogFailed(Exception exception, Guid jobId);
}

/// <summary>
/// Queues the jobs nobody runs: a row that is queued for longer than <see cref="Every"/> (the queue did not take it after the publish, or the
/// host stopped before it asked) and a row that is running for longer than <see cref="DynamicSchemaJobRunner.StaleAfter"/> (its host died).
/// When the host starts and then every <see cref="Every"/>. A job queued twice runs once: the second runner finds it running.
/// </summary>
internal sealed partial class DynamicSchemaJobSweep(IServiceScopeFactory scopes, TimeProvider clock, ILogger<DynamicSchemaJobSweep> logger) : BackgroundService
{
    internal static readonly TimeSpan Every = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (true)
            {
                try
                {
                    await SweepAsync(stoppingToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    LogFailed(exception);
                }

                await Task.Delay(Every, clock, stoppingToken);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <returns>How many jobs were queued again.</returns>
    internal async Task<int> SweepAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var now = clock.GetUtcNow();
        // of every tenant: a job is the installation's work. The few rows that are not through are compared here, not by the database
        // (SQLite does not compare times)
        var open = await scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>().Set<DynamicSchemaJob>().AsNoTracking()
            .Where(j => j.Status == DynamicSchemaJobStatus.Queued || j.Status == DynamicSchemaJobStatus.Running).ToListAsync(cancellationToken);
        var left = open.Where(j => j.Status == DynamicSchemaJobStatus.Queued ? j.CreatedAt < now - Every : j.StartedAt < now - DynamicSchemaJobRunner.StaleAfter).ToList();
        foreach (var job in left)
        {
            // as who started it, like the publish queued it
            using var actor = CurrentUserScope.Begin(new ImpersonatedUser(job.UserId == Guid.Empty ? null : job.UserId, job.TenantId));
            scope.ServiceProvider.GetRequiredService<IBackgroundJobs>().Enqueue<DynamicSchemaJobRunner, Guid>(job.Id);
        }

        return left.Count;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Looking for jobs on the records of schemas that nobody runs failed; it is tried again.")]
    private partial void LogFailed(Exception exception);
}
