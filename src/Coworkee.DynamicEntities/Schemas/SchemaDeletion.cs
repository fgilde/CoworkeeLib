using System.Globalization;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Contracts.Realtime;
using Coworkee.Core.Results;
using Coworkee.Core.Security;
using Coworkee.DynamicEntities.Documents;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Persistence;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.DynamicEntities.ValueLists;
using Coworkee.Extraction;
using Coworkee.Files.Attachments;
using Coworkee.Identity.Domain;
using Coworkee.Infrastructure.Auditing;
using Coworkee.Infrastructure.Persistence;
using Coworkee.OData;
using Coworkee.OData.DataFilters;
using Coworkee.OData.Transfer;
using Coworkee.Realtime;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.DynamicEntities.Schemas;

/// <summary>What deleting the archived schema for good takes with it (of every tenant) and what keeps it (<see cref="DynamicSchemaDeletionDto.Blockers"/>).</summary>
[RequiresPermission(DynamicEntitiesPermissions.Schemas.Manage)]
[HostOnly]
public sealed record DeleteSchemaPreviewQuery(string Key) : IQuery<Result<DynamicSchemaDeletionDto>>;

/// <summary>
/// Deletes an archived schema for good, in a job (the answer is its key): the table with the records of every tenant, their files, the versions,
/// the documents waiting for an import, the reference pictures, the data filters of its list and the grants of its permissions. The audit trail stays.
/// <paramref name="Confirm"/> is the key typed again.
/// </summary>
[RequiresPermission(DynamicEntitiesPermissions.Schemas.Manage)]
[HostOnly]
[AiTool(Exclude = true)]
public sealed record DeleteSchemaCommand(string Key, string Confirm) : ICommand<Result<Guid>>;

internal sealed class DeleteSchemaValidator : AbstractValidator<DeleteSchemaCommand>
{
    public DeleteSchemaValidator() =>
        RuleFor(c => c.Confirm).Must((c, confirm) => string.Equals(confirm, c.Key, StringComparison.Ordinal)).WithMessage("Type the key of the schema to delete it.");
}

/// <summary>The mappings that read or write records of a set: such a set is not deleted for good.</summary>
internal sealed class DynamicMappingSetUsage(CoworkeeDbContext db) : IEntitySetUsage
{
    public const string Kind = "mapping";

    public async Task<IReadOnlyList<EntitySetUse>> UsesAsync(string entitySet, CancellationToken cancellationToken) =>
        [.. (await db.Set<DynamicMapping>().AsNoTracking().Where(m => m.SourceSet == entitySet || m.TargetSet == entitySet).OrderBy(m => m.Title).Select(m => m.Title)
            .ToListAsync(cancellationToken)).Select(title => new EntitySetUse(Kind, title))];
}

internal sealed class SchemaDeletion(
    CoworkeeDbContext db, SchemaStore store, DynamicDdl ddl, DynamicRuntime runtime, IRecordAttachments attachments, IEnumerable<IEntitySetUsage> usages,
    ICurrentUser currentUser, TimeProvider clock, QueuedAfterCommit afterCommit, IRealtimePublisher realtime)
    : IHandler<DeleteSchemaPreviewQuery, Result<DynamicSchemaDeletionDto>>,
      IHandler<DeleteSchemaCommand, Result<Guid>>
{
    public const string NotArchivedCode = "dynamic.not_archived";

    public const string DeclaredInCodeCode = "dynamic.declared_in_code";

    public const string ReferencedCode = "dynamic.referenced";

    public const string UsedCode = "dynamic.used";

    public const string JobRunningCode = "dynamic.job_running";

    public async Task<Result<DynamicSchemaDeletionDto>> HandleAsync(DeleteSchemaPreviewQuery query, CancellationToken cancellationToken)
    {
        if (await db.Set<DynamicSchema>().AsNoTracking().SingleOrDefaultAsync(s => s.Key == query.Key, cancellationToken) is not { } schema)
        {
            return SchemaStore.NotFound;
        }

        long children = 0;
        foreach (var (key, owner) in await store.OwnerKeysAsync(schema.Id, cancellationToken))
        {
            if (owner == schema.Key && await db.Set<DynamicSchema>().AsNoTracking().SingleAsync(s => s.Key == key, cancellationToken) is var child)
            {
                children += await store.CountAsync(child, null, cancellationToken);
            }
        }

        var files = await db.Set<RecordAttachment>().IgnoreQueryFilters().CountAsync(a => a.EntityType == schema.EntitySet, cancellationToken);
        return new DynamicSchemaDeletionDto(
            schema.Key, await store.CountAsync(schema, null, cancellationToken), files, children, SchemaStore.Problems(await BlockersAsync(schema, cancellationToken)));
    }

    public async Task<Result<Guid>> HandleAsync(DeleteSchemaCommand command, CancellationToken cancellationToken)
    {
        if (await db.Set<DynamicSchema>().AsNoTracking().SingleOrDefaultAsync(s => s.Key == command.Key, cancellationToken) is not { } schema)
        {
            return SchemaStore.NotFound;
        }

        if (await BlockersAsync(schema, cancellationToken) is { Count: > 0 } blockers)
        {
            return SchemaStore.Combine(blockers);
        }

        var job = new DynamicSchemaJob
        {
            Kind = DynamicSchemaJobKind.Delete,
            SchemaKey = schema.Key,
            Status = DynamicSchemaJobStatus.Queued,
            UserId = currentUser.UserId ?? Guid.Empty,
            TenantId = currentUser.TenantId,
            CreatedAt = clock.GetUtcNow(),
        };
        db.Add(job);
        afterCommit.Add(job.Id);
        return job.Id;
    }

    /// <summary>
    /// What keeps the schema: not archived, declared in code, referred to by another schema, named by a mapping or a binding, a job on it.
    /// The <paramref name="job"/> that deletes it is no blocker of itself, nor are other deletions of it: the first that runs takes them along.
    /// </summary>
    public async Task<IReadOnlyList<Error>> BlockersAsync(DynamicSchema schema, CancellationToken cancellationToken, Guid? job = null)
    {
        var blockers = new List<Error>();
        if (schema.ArchivedAt is null)
        {
            blockers.Add(Error.Conflict(NotArchivedCode, "Only an archived schema can be deleted for good. Archive it first."));
        }

        if (schema.Source == DynamicSchemaSource.Code)
        {
            blockers.Add(Error.Conflict(DeclaredInCodeCode, "The app declares the schema in its code: it would come back at the next start. Remove it from the code first."));
        }

        // every column a version ever had and the draft: a reference that was published once still has its values in the other table
        foreach (var other in await db.Set<DynamicSchema>().AsNoTracking().Where(s => s.Id != schema.Id).OrderBy(s => s.Key)
                     .Select(s => new { s.Key, s.Columns, s.Draft }).ToListAsync(cancellationToken))
        {
            if (DynamicDefinitionJson.ParseColumns(other.Columns).Any(c => c.Target == schema.Key) || Lenient(other.Draft)?.Properties.Any(p => p.Reference?.Target == schema.Key) == true)
            {
                blockers.Add(Named(ReferencedCode, "The schema {0} refers to its records.", other.Key));
            }
        }

        foreach (var usage in usages)
        {
            foreach (var use in await usage.UsesAsync(schema.EntitySet, cancellationToken))
            {
                blockers.Add(Named($"{UsedCode}.{use.Kind}", "{0} uses its records.", use.Name));
            }
        }

        if (await db.Set<DynamicSchemaJob>().AsNoTracking().AnyAsync(j => j.SchemaKey == schema.Key && j.Id != job
                && (job == null || j.Kind != DynamicSchemaJobKind.Delete)
                && (j.Status == DynamicSchemaJobStatus.Queued || j.Status == DynamicSchemaJobStatus.Running), cancellationToken))
        {
            blockers.Add(Error.Conflict(JobRunningCode, "A job on the records of the schema waits or runs. Wait until it is done."));
        }

        return blockers;
    }

    /// <summary>The job: everything goes in one transaction with the table (<see cref="DynamicDdl.DropTableAsync"/>), then every host follows.</summary>
    internal async Task<Result> RunAsync(DynamicSchemaJob job, CancellationToken cancellationToken)
    {
        if (await db.Set<DynamicSchema>().SingleOrDefaultAsync(s => s.Key == job.SchemaKey, cancellationToken) is not { } schema)
        {
            // deleted by an earlier run
            return Result.Success();
        }

        if (await BlockersAsync(schema, cancellationToken, job.Id) is { Count: > 0 } blockers)
        {
            return SchemaStore.Combine(blockers);
        }

        var (key, set) = (schema.Key, schema.EntitySet);
        var permissions = $"Dynamic.{key}.";
        // before the transaction: its first statement drops the table
        var perTenant = await store.CountPerTenantAsync(schema, cancellationToken);
        IReadOnlyList<Error> late = [];
        Result dropped;
        try
        {
            dropped = await DropAsync();
        }
        catch (Blocked)
        {
            return SchemaStore.Combine(late);
        }

        if (!dropped.IsSuccess)
        {
            return dropped;
        }

        await runtime.EnsureCurrentAsync(cancellationToken);
        await realtime.PublishAsync(null, DynamicEntitiesTopics.Schemas, RealtimeEventTypes.Signal, new object(), CancellationToken.None);
        return Result.Success();

        Task<Result> DropAsync() => ddl.DropTableAsync(set, async context =>
        {
            // again under the lock of the tables: a mapping, a reference or a job may have come since the check above
            await context.Entry(schema).ReloadAsync(cancellationToken);
            if ((late = await BlockersAsync(schema, cancellationToken, job.Id)).Count > 0)
            {
                throw new Blocked();
            }

            var filesPerTenant = (await context.Set<RecordAttachment>().IgnoreQueryFilters().Where(a => a.EntityType == set)
                .GroupBy(a => a.TenantId).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(cancellationToken)).ToDictionary(g => g.Key, g => g.Count);
            await attachments.DeleteAllOfTypeAsync(set, cancellationToken);
            context.RemoveRange(await context.Set<DynamicSchemaVersion>().Where(v => v.SchemaId == schema.Id).ToListAsync(cancellationToken));
            context.RemoveRange(await context.Set<DynamicSchemaJob>().Where(j => j.SchemaKey == key && j.Id != job.Id).ToListAsync(cancellationToken));
            var documents = await context.Set<DynamicImportDocument>().IgnoreQueryFilters().Where(d => d.SchemaKey == key).ToListAsync(cancellationToken);
            context.RemoveRange(documents);
            if (context.Model.FindEntityType(typeof(StoredExtraction)) is not null && documents.Count > 0)
            {
                // what was read from the documents (dynamic-{key}-{version}) goes with them
                var sources = documents.Select(d => d.Id.ToString()).ToList();
                context.RemoveRange(await context.Set<StoredExtraction>().IgnoreQueryFilters()
                    .Where(e => e.SourceKind == DocumentImportSources.ImportKind && sources.Contains(e.SourceId)).ToListAsync(cancellationToken));
            }

            context.RemoveRange(await context.Set<DynamicReferenceImage>().IgnoreQueryFilters().Where(i => i.SchemaKey == key).ToListAsync(cancellationToken));
            context.RemoveRange(await context.Set<DataFilter>().IgnoreQueryFilters().Where(f => f.EntitySet == set).ToListAsync(cancellationToken));
            if (context.Model.FindEntityType(typeof(ExportSchedule)) is not null)
            {
                // a scheduled export of the list would fail at every run
                context.RemoveRange(await context.Set<ExportSchedule>().IgnoreQueryFilters().Where(e => e.EntitySet == set).ToListAsync(cancellationToken));
            }

            context.RemoveRange(await context.Set<DataFilterLink>().IgnoreQueryFilters().Where(l => l.EntitySet == set || l.TargetSet == set).ToListAsync(cancellationToken));
            // a schema made again under the key starts without the grants of this one
            context.RemoveRange(await context.Set<PermissionGrant>().IgnoreQueryFilters().Where(g => g.Name.StartsWith(permissions)).ToListAsync(cancellationToken));
            context.Remove(schema);
            // every tenant that lost records or files reads it in its own audit trail; the tenant that deleted it, too
            foreach (var tenant in perTenant.Keys.Union(filesPerTenant.Keys).Append(job.TenantId ?? Guid.Empty).Where(t => t != Guid.Empty).Distinct())
            {
                context.Add(new AuditEntry
                {
                    TenantId = tenant,
                    EntityType = nameof(DynamicSchema),
                    EntityId = schema.Id.ToString(),
                    Action = AuditAction.Deleted,
                    ActorId = job.UserId == Guid.Empty ? null : job.UserId,
                    OccurredAt = clock.GetUtcNow(),
                    Reason = "Deleted for good with its records and their files.",
                    Changes =
                    [
                        new AuditChange { Property = nameof(DynamicSchema.Key), OldValue = key },
                        new AuditChange { Property = nameof(DynamicSchema.EntitySet), OldValue = set },
                        new AuditChange { Property = "Records", OldValue = perTenant.GetValueOrDefault(tenant).ToString(CultureInfo.InvariantCulture) },
                        new AuditChange { Property = "Files", OldValue = filesPerTenant.GetValueOrDefault(tenant).ToString(CultureInfo.InvariantCulture) },
                    ],
                });
            }

            var records = (int)Math.Min(perTenant.Values.Sum(), int.MaxValue);
            (job.Total, job.Processed) = (records, records);
            await runtime.BumpAsync(context, cancellationToken);
        }, cancellationToken);
    }

    // the blockers found under the lock end the transaction: nothing of it is saved
    private sealed class Blocked : Exception;

    private static Error Named(string code, string message, string name) =>
        new(code, string.Format(CultureInfo.InvariantCulture, message, name), ErrorKind.Conflict, new Dictionary<string, string[]> { [name] = [name] }, message, [name]);

    private static DynamicSchemaDefinition? Lenient(string? draft)
    {
        try
        {
            return draft is null ? null : DynamicDefinitionJson.Parse(draft);
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }
}
