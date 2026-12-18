using System.Globalization;
using System.Text.Json;
using Coworkee.BackgroundJobs;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Contracts.Realtime;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Persistence;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.Infrastructure.Auditing;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Realtime;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Coworkee.DynamicEntities.Schemas;

/// <summary>
/// Runs a queued job on the records of a schema: the values of the properties that got a new type are converted into their new columns, in no
/// transaction (every record is written on its own and the conversion can run again). Bulk work: the audit trail gets one entry for the job
/// and the clients one message to load the records again, none per record. Never throws: a retry would only do the same again.
/// </summary>
internal sealed partial class DynamicSchemaJobRunner(
    CoworkeeDbContext db, DynamicDdl ddl, DynamicRuntime runtime, IRealtimePublisher realtime, TimeProvider clock, ILogger<DynamicSchemaJobRunner> logger)
    : IBackgroundJob<Guid>
{
    public async Task ExecuteAsync(Guid id, CancellationToken cancellationToken)
    {
        // no row: it was erased with its user's data
        if (await db.Set<DynamicSchemaJob>().SingleOrDefaultAsync(j => j.Id == id, cancellationToken) is not { Status: DynamicSchemaJobStatus.Queued, Kind: DynamicSchemaJobKind.Convert } job)
        {
            return;
        }

        try
        {
            (job.Status, job.StartedAt) = (DynamicSchemaJobStatus.Running, clock.GetUtcNow());
            await db.SaveChangesAsync(cancellationToken);
            await runtime.EnsureCurrentAsync(cancellationToken);
            foreach (var conversion in JsonSerializer.Deserialize<List<DynamicConversion>>(job.Args ?? "[]", DynamicDefinitionJson.Options) ?? [])
            {
                var done = await ddl.ConvertAsync(runtime.Current, job.SchemaKey, conversion, cancellationToken);
                (job.Processed, job.Failed) = (job.Processed + done.Converted, job.Failed + done.Unconvertible);
                job.Total = job.Processed + job.Failed;
                // also how the job learns that its row is gone
                await db.SaveChangesAsync(cancellationToken);
            }

            (job.Status, job.FinishedAt) = (DynamicSchemaJobStatus.Completed, clock.GetUtcNow());
            db.Add(new AuditEntry
            {
                TenantId = job.TenantId,
                EntityType = nameof(DynamicSchema),
                EntityId = (await db.Set<DynamicSchema>().AsNoTracking().Where(s => s.Key == job.SchemaKey).Select(s => (Guid?)s.Id).SingleOrDefaultAsync(cancellationToken))?.ToString() ?? job.SchemaKey,
                Action = AuditAction.Updated,
                ActorId = job.UserId,
                OccurredAt = clock.GetUtcNow(),
                Reason = "Values converted after a property got a new type.",
                Changes =
                [
                    new AuditChange { Property = "ConvertedRecords", NewValue = job.Processed.ToString(CultureInfo.InvariantCulture) },
                    new AuditChange { Property = "NotConvertedRecords", NewValue = job.Failed.ToString(CultureInfo.InvariantCulture) },
                ],
            });
            await db.SaveChangesAsync(CancellationToken.None);

            // one message for the whole set, to the tenant the job was started in; the others load again on the signal every tenant gets
            await realtime.PublishAsync(job.TenantId, RealtimeTopics.Type(job.SchemaKey), RealtimeEventTypes.EntityChanged,
                new EntityChangedPayload(job.SchemaKey, string.Empty, EntityChangedPayload.Updated, []), CancellationToken.None);
            await realtime.PublishAsync(null, DynamicEntitiesTopics.Schemas, RealtimeEventTypes.Signal, new object(), CancellationToken.None);
        }
        catch (DbUpdateConcurrencyException)
        {
            // the row was erased or changed by someone else meanwhile: nothing is left to report to. What was converted stays converted
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            LogFailed(exception, id);
            (job.Status, job.FinishedAt) = (DynamicSchemaJobStatus.Failed, clock.GetUtcNow());
            // what failed may name values of records: into the log only
            job.Message = "The conversion failed unexpectedly. What was converted stays.";
            try
            {
                await db.SaveChangesAsync(CancellationToken.None);
            }
            catch (DbUpdateException)
            {
                // the row is gone too
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The job {JobId} on the records of a schema failed.")]
    private partial void LogFailed(Exception exception, Guid jobId);
}
