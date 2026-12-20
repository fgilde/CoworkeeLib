using System.Text.Json;
using Coworkee.Application.Messaging;
using Coworkee.BackgroundJobs;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Core.Results;
using Coworkee.Core.Security;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Persistence;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Coworkee.DynamicEntities.Schemas;

/// <summary>
/// Publish: the draft becomes the next version, the table gets the columns it lacks, and every host serves it. The steps and what each failure
/// leaves behind:
/// <list type="number">
/// <item>This host follows the stored generation. Nothing written.</item>
/// <item>The stored schema is read (not tracked): none, a stale token, archived, no draft, a draft or version of a newer library: an error, nothing written.</item>
/// <item>The draft passes the rules and the columns are planned. An error: nothing written.</item>
/// <item>The candidate model is built at this host's generation. A schema that cannot be built as it would be stored: an error, nothing written.</item>
/// <item>
/// <see cref="DynamicDdl.ApplyAsync"/>: under the lock and in its one transaction the statements run, then the schema row (columns, current
/// version, no draft), the version row, the job row of a conversion and the generation are saved. Busy, a failed statement, values that are not
/// unique, a schema someone changed meanwhile: everything is rolled back. Another host published meanwhile (<see cref="DynamicDdl.Stale"/>):
/// rolled back, and the steps run again from the first (three times at most).
/// </item>
/// <item>After the commit this host follows, so the answer is given by a host that serves the version. The job is queued; when that fails, later by the sweep.</item>
/// </list>
/// The handler runs in no transaction (the pipeline opens none) and saves nothing itself: the rows are saved inside step 5.
/// </summary>
internal sealed partial class PublishSchemaHandler(
    CoworkeeDbContext db, SchemaStore store, DynamicDdl ddl, DynamicRuntime runtime, IBackgroundJobs jobs, ICurrentUser currentUser, TimeProvider clock,
    ILogger<PublishSchemaHandler> logger)
    : IHandler<PreviewPublishQuery, Result<PublishPreviewDto>>,
      IHandler<PublishSchemaCommand, Result<DynamicSchemaVersionDto>>
{
    public async Task<Result<PublishPreviewDto>> HandleAsync(PreviewPublishQuery query, CancellationToken cancellationToken)
    {
        // the conversion is previewed on the model of this host: it has to be the stored one
        await runtime.EnsureCurrentAsync(cancellationToken);
        var prepared = await PrepareAsync(query.Key, null, cancellationToken);
        if (!prepared.IsSuccess)
        {
            return prepared.Error!;
        }

        var (stored, draft, errors) = prepared.Value;
        var records = await store.CountAsync(stored.Schema, null, cancellationToken);
        if (errors.Count > 0)
        {
            return new PublishPreviewDto(new DynamicDiff([]), [], [], records, SchemaStore.Problems(errors));
        }

        var plan = DynamicColumnPlan.Plan(stored.Columns, draft, stored.Schema.CurrentVersion + 1);
        var conversions = new List<DynamicConversionPreviewDto>();
        foreach (var conversion in plan.Conversions)
        {
            var (from, to) = (plan.Columns.Single(c => c.Id == conversion.FromColumn), plan.Columns.Single(c => c.Id == conversion.ToColumn));
            // a host that does not serve the schema (it could not build it) has no records to look at
            var preview = runtime.Current.ByKey(stored.Schema.Key) is { } set && set.Columns.Any(c => c.Id == from.Id)
                ? await ddl.PreviewConversionAsync(runtime.Current, stored.Schema.Key, from.Id, to.Type, cancellationToken)
                : new DynamicConversionPreview(0, 0, []);
            conversions.Add(new(
                conversion.PropertyId, draft.Properties.Single(p => p.Id == conversion.PropertyId).Name, from.Type, to.Type, preview.Total, preview.Convertible,
                [.. preview.Samples.Select(s => new DynamicUnconvertibleDto(s.RecordId, s.Value))]));
        }

        return new PublishPreviewDto(DynamicVersionDiff.Compare(stored.CurrentDefinition, draft), [.. plan.Added.Select(c => c.Name)], conversions, records, []);
    }

    public async Task<Result<DynamicSchemaVersionDto>> HandleAsync(PublishSchemaCommand command, CancellationToken cancellationToken)
    {
        DynamicSchemaJob? job = null;
        var published = await store.PublishAsync<DynamicSchemaVersionDto>(async () =>
        {
            var prepared = await PrepareAsync(command.Key, command.ConcurrencyToken, cancellationToken);
            if (!prepared.IsSuccess)
            {
                return prepared.Error!;
            }

            var (stored, draft, errors) = prepared.Value;
            if (errors.Count > 0)
            {
                return SchemaStore.Combine(errors);
            }

            var schema = stored.Schema;
            var plan = DynamicColumnPlan.Plan(stored.Columns, draft, schema.CurrentVersion + 1);
            var convert = plan.Conversions.Where(c => command.Convert.Contains(c.PropertyId)).ToList();
            if (convert.Count != command.Convert.Distinct().Count())
            {
                return Error.Validation("convert", "Only properties whose type changes can be converted.");
            }

            var existing = await db.Set<DynamicSchemaVersion>().AsNoTracking().Where(v => v.SchemaId == schema.Id).OrderBy(v => v.Number).ToListAsync(cancellationToken);
            var version = new DynamicSchemaVersion
            {
                SchemaId = schema.Id,
                Number = schema.CurrentVersion + 1,
                Definition = DynamicDefinitionJson.Serialize(plan.Definition),
                PublishedAt = clock.GetUtcNow(),
                PublishedBy = currentUser.UserId,
                Note = command.Note,
            };
            job = convert.Count == 0 ? null : new DynamicSchemaJob
            {
                Kind = DynamicSchemaJobKind.Convert,
                SchemaKey = schema.Key,
                Status = DynamicSchemaJobStatus.Queued,
                Args = JsonSerializer.Serialize(convert, DynamicDefinitionJson.Options),
                UserId = currentUser.UserId ?? Guid.Empty,
                TenantId = currentUser.TenantId,
                CreatedAt = clock.GetUtcNow(),
            };
            // the copy that was read, as it is after the publish; its Version is the token it was read with
            (schema.Columns, schema.CurrentVersion, schema.Draft) = (DynamicDefinitionJson.SerializeColumns(plan.Columns), version.Number, null);
            return (new Publication(schema, IsNew: false, existing, [version], job), SchemaStore.ToDto(version, plan.Definition));
        }, cancellationToken);

        if (published.IsSuccess && job is not null)
        {
            // after the commit: the job reads its row. The version is live whatever becomes of the job: a queue that cannot take it now, or a
            // host that stops right here, leaves the row queued, and the sweep (DynamicSchemaJobSweep) queues it again
            try
            {
                jobs.Enqueue<DynamicSchemaJobRunner, Guid>(job.Id);
            }
            catch (Exception exception)
            {
                LogNotQueued(exception, job.Id);
            }
        }

        return published;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The job {JobId} on the records of a schema could not be queued; it is queued again later.")]
    private partial void LogNotQueued(Exception exception, Guid jobId);

    // the stored schema with its draft and what the rules say about the draft
    private async Task<Result<(StoredSchema Stored, DynamicSchemaDefinition Draft, IReadOnlyList<Error> Errors)>> PrepareAsync(string key, uint? token, CancellationToken cancellationToken)
    {
        var loaded = await store.LoadAsync(key, token, tracked: false, cancellationToken);
        if (!loaded.IsSuccess)
        {
            return loaded.Error!;
        }

        var stored = loaded.Value;
        if (stored.Schema.ArchivedAt is not null)
        {
            return SchemaStore.Archived;
        }

        if (stored.Draft is not { } draft)
        {
            return SchemaStore.NoDraft;
        }

        var context = await store.ContextAsync(
            stored.Schema, stored.Columns, stored.OwnerPropertyId, await store.CountAsync(stored.Schema, null, cancellationToken) > 0, cancellationToken);
        return (stored, draft, DynamicDefinitionRules.Check(draft, context));
    }
}
