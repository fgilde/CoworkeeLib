using System.Text.Json;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Core.Results;
using Coworkee.Core.Security;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Persistence;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.DynamicEntities.Schemas;

/// <summary>
/// The schema administration but publish and transfer. Every write reads the stored schema first (<see cref="SchemaStore.LoadAsync"/>): a draft or
/// a version of a newer library is never written over, and a definition from a request is normalised and passes the rules before it is stored.
/// </summary>
internal sealed class SchemaHandlers(
    CoworkeeDbContext db, SchemaStore store, DynamicDdl ddl, DynamicRuntime runtime, ICurrentUser currentUser, TimeProvider clock, IPermissionChecker permissions)
    : IHandler<ListSchemasQuery, Result<IReadOnlyList<DynamicSchemaDto>>>,
      IHandler<GetSchemaQuery, Result<DynamicSchemaDetailDto>>,
      IHandler<CreateSchemaCommand, Result<DynamicSchemaDto>>,
      IHandler<UpdateSchemaCommand, Result<DynamicSchemaDto>>,
      IHandler<SaveDraftCommand, Result<DynamicSchemaDto>>,
      IHandler<DiscardDraftCommand, Result<DynamicSchemaDto>>,
      IHandler<ArchiveSchemaCommand, Result<DynamicSchemaDto>>,
      IHandler<RestoreSchemaCommand, Result<DynamicSchemaDto>>,
      IHandler<UnusedColumnsQuery, Result<IReadOnlyList<UnusedColumnDto>>>,
      IHandler<RemoveColumnsCommand, Result>,
      IHandler<ListSchemaJobsQuery, Result<IReadOnlyList<DynamicSchemaJobDto>>>,
      IHandler<GetSchemaJobQuery, Result<DynamicSchemaJobDto>>
{
    private const int RecentJobs = 50;

    public async Task<Result<IReadOnlyList<DynamicSchemaDto>>> HandleAsync(ListSchemasQuery query, CancellationToken cancellationToken)
    {
        var list = new List<DynamicSchemaDto>();
        // ponytail: one count per schema; one statement over all tables when an installation has hundreds of schemas
        foreach (var schema in await db.Set<DynamicSchema>().AsNoTracking().OrderBy(s => s.Key).ToListAsync(cancellationToken))
        {
            list.Add(SchemaStore.ToDto(schema, Lenient(schema.Draft), await store.CountAsync(schema, null, cancellationToken)));
        }

        return list;
    }

    public async Task<Result<DynamicSchemaDetailDto>> HandleAsync(GetSchemaQuery query, CancellationToken cancellationToken)
    {
        if (await db.Set<DynamicSchema>().AsNoTracking().SingleOrDefaultAsync(s => s.Key == query.Key, cancellationToken) is not { } schema)
        {
            return SchemaStore.NotFound;
        }

        try
        {
            // a definition in a higher format shows as far as this library reads it (it says its format); one it cannot read at all is an error
            var versions = (await db.Set<DynamicSchemaVersion>().AsNoTracking().Where(v => v.SchemaId == schema.Id).OrderBy(v => v.Number).ToListAsync(cancellationToken))
                .Select(v => SchemaStore.ToDto(v, DynamicDefinitionJson.Parse(v.Definition))).ToList();
            return new DynamicSchemaDetailDto(
                SchemaStore.ToDto(schema, schema.Draft is null ? null : DynamicDefinitionJson.Parse(schema.Draft), await store.CountAsync(schema, null, cancellationToken)),
                versions, DynamicDefinitionJson.ParseColumns(schema.Columns));
        }
        catch (JsonException)
        {
            return DynamicDefinitionRules.Newer;
        }
    }

    public async Task<Result<DynamicSchemaDto>> HandleAsync(CreateSchemaCommand command, CancellationToken cancellationToken)
    {
        var schema = new DynamicSchema
        {
            Key = command.Request.Key,
            EntitySet = command.Request.EntitySet,
            Draft = DynamicDefinitionJson.Serialize(DynamicSchemaDefinition.Empty),
        };
        SchemaStore.Apply(schema, command.Request);
        if (Unpublished(DynamicDefinitionRules.Check(DynamicSchemaDefinition.Empty, await store.ContextAsync(schema, [], null, false, cancellationToken))) is { Count: > 0 } errors)
        {
            return SchemaStore.Combine(errors);
        }

        db.Add(schema);
        return await store.CommitAsync(hostsFollow: false, cancellationToken) ?? Result<DynamicSchemaDto>.Success(SchemaStore.ToDto(schema, DynamicSchemaDefinition.Empty, 0));
    }

    public async Task<Result<DynamicSchemaDto>> HandleAsync(UpdateSchemaCommand command, CancellationToken cancellationToken)
    {
        var loaded = await store.LoadAsync(command.Key, command.ConcurrencyToken, tracked: true, cancellationToken);
        if (!loaded.IsSuccess)
        {
            return loaded.Error!;
        }

        var (stored, schema) = (loaded.Value, loaded.Value.Schema);
        if (schema.ArchivedAt is not null)
        {
            return SchemaStore.Archived;
        }

        var published = schema.CurrentVersion > 0;
        if (published && (command.Request.Key != schema.Key || command.Request.EntitySet != schema.EntitySet))
        {
            // the key is the name of the record type, of the permissions and of the audit trail, the entity set the table and the route
            return Error.Conflict(SchemaStore.NameFixedCode, "The key and the entity set of a schema cannot change after it was published.");
        }

        (schema.Key, schema.EntitySet) = (command.Request.Key, command.Request.EntitySet);
        SchemaStore.Apply(schema, command.Request);
        var errors = DynamicDefinitionRules.Check(stored.CurrentDefinition ?? stored.Draft ?? DynamicSchemaDefinition.Empty, await ContextAsync(stored, cancellationToken));
        if ((published ? errors : Unpublished(errors)) is { Count: > 0 } refused)
        {
            return SchemaStore.Combine(refused);
        }

        // what a published schema says about itself is part of its entity set (titles, tenants, permissions): every host builds it again
        return await store.CommitAsync(hostsFollow: published, cancellationToken) ?? await DtoAsync(stored, stored.Draft, cancellationToken);
    }

    public async Task<Result<DynamicSchemaDto>> HandleAsync(SaveDraftCommand command, CancellationToken cancellationToken)
    {
        var loaded = await store.LoadAsync(command.Key, command.ConcurrencyToken, tracked: true, cancellationToken);
        var normalised = SchemaStore.Normalise(command.Draft);
        if ((loaded.Error ?? normalised.Error) is { } failed)
        {
            return failed;
        }

        var (stored, schema, draft) = (loaded.Value, loaded.Value.Schema, normalised.Value);
        if (schema.ArchivedAt is not null)
        {
            return SchemaStore.Archived;
        }

        if (DynamicDefinitionRules.Check(draft, await ContextAsync(stored, cancellationToken)) is { Count: > 0 } errors)
        {
            return SchemaStore.Combine(errors);
        }

        if (schema.Source == DynamicSchemaSource.Code && stored.CurrentDefinition is { } declared && CodeSchemaSync.Check(declared, draft) is { } fromCode)
        {
            return fromCode;
        }

        // only after the rules: the comparison takes two definitions that passed them
        if (stored.CurrentDefinition is { } current && DynamicVersionDiff.Compare(current, draft).Cosmetic)
        {
            // the one gate of the cosmetic path: it also refuses what needs a column, and gives every property the column the version gave it
            var cosmetic = DynamicColumnPlan.Cosmetic(stored.Columns, current, draft, schema.CurrentVersion);
            if (cosmetic.IsSuccess)
            {
                stored.Current!.Definition = DynamicDefinitionJson.Serialize(cosmetic.Value);
                schema.Draft = null;
                // the schema changes with its version, also when only the version row does: someone publishing meanwhile conflicts with it
                schema.ModifiedAt = clock.GetUtcNow();
                return await store.CommitAsync(hostsFollow: true, cancellationToken) ?? await DtoAsync(stored, null, cancellationToken);
            }

            if (cosmetic.Error!.Code != DynamicColumnPlan.NotCosmetic)
            {
                return cosmetic.Error;
            }
        }

        schema.Draft = DynamicDefinitionJson.Serialize(draft);
        return await store.CommitAsync(hostsFollow: false, cancellationToken) ?? await DtoAsync(stored, draft, cancellationToken);
    }

    public async Task<Result<DynamicSchemaDto>> HandleAsync(DiscardDraftCommand command, CancellationToken cancellationToken)
    {
        var loaded = await store.LoadAsync(command.Key, command.ConcurrencyToken, tracked: true, cancellationToken);
        if (!loaded.IsSuccess)
        {
            return loaded.Error!;
        }

        // a schema that was never published keeps a draft: the empty one it began with
        var draft = loaded.Value.Schema.CurrentVersion == 0 ? DynamicSchemaDefinition.Empty : null;
        loaded.Value.Schema.Draft = draft is null ? null : DynamicDefinitionJson.Serialize(draft);
        return await store.CommitAsync(hostsFollow: false, cancellationToken) ?? await DtoAsync(loaded.Value, draft, cancellationToken);
    }

    public async Task<Result<DynamicSchemaDto>> HandleAsync(ArchiveSchemaCommand command, CancellationToken cancellationToken)
    {
        var loaded = await store.LoadAsync(command.Key, command.ConcurrencyToken, tracked: true, cancellationToken);
        if (!loaded.IsSuccess)
        {
            return loaded.Error!;
        }

        var schema = loaded.Value.Schema;
        if (schema.ArchivedAt is null)
        {
            // records that belong to a record of this schema would be left without what they belong to (and without its permissions)
            foreach (var (key, owner) in await store.OwnerKeysAsync(schema.Id, cancellationToken))
            {
                if (owner == schema.Key && await db.Set<DynamicSchema>().AsNoTracking().SingleAsync(s => s.Key == key, cancellationToken) is var child
                    && await store.CountAsync(child, null, cancellationToken) > 0)
                {
                    return Error.Conflict(SchemaStore.OwnerInUseCode, "The schema cannot be archived while records of {0} belong to its records.", key);
                }
            }

            schema.ArchivedAt = clock.GetUtcNow();
        }

        return await store.CommitAsync(hostsFollow: schema.CurrentVersion > 0, cancellationToken) ?? await DtoAsync(loaded.Value, loaded.Value.Draft, cancellationToken);
    }

    public async Task<Result<DynamicSchemaDto>> HandleAsync(RestoreSchemaCommand command, CancellationToken cancellationToken)
    {
        var loaded = await store.LoadAsync(command.Key, command.ConcurrencyToken, tracked: true, cancellationToken);
        if (!loaded.IsSuccess)
        {
            return loaded.Error!;
        }

        loaded.Value.Schema.ArchivedAt = null;
        return await store.CommitAsync(hostsFollow: loaded.Value.Schema.CurrentVersion > 0, cancellationToken) ?? await DtoAsync(loaded.Value, loaded.Value.Draft, cancellationToken);
    }

    public async Task<Result<IReadOnlyList<UnusedColumnDto>>> HandleAsync(UnusedColumnsQuery query, CancellationToken cancellationToken)
    {
        var unused = await UnusedAsync(query.Key, cancellationToken);
        if (!unused.IsSuccess)
        {
            return unused.Error!;
        }

        var list = new List<UnusedColumnDto>();
        foreach (var column in unused.Value.Columns)
        {
            // the first column of a property holds its value (the amount of money, the key of a reference)
            list.Add(new(column.Id, column.Name, column.Type, await store.CountAsync(unused.Value.Schema, DynamicNames.Columns(column)[0], cancellationToken)));
        }

        return list;
    }

    public async Task<Result> HandleAsync(RemoveColumnsCommand command, CancellationToken cancellationToken)
    {
        var unused = await UnusedAsync(command.Key, cancellationToken);
        if (!unused.IsSuccess)
        {
            return unused.Error!;
        }

        if (command.ColumnIds.Except(unused.Value.Columns.Select(c => c.Id)).Any())
        {
            return Error.Conflict(DynamicDdl.ColumnInUse, "Only columns no version of the schema uses can be removed.");
        }

        // first the column list without them and the generation, and this host on it; only then the columns go: a host that still has the old
        // model is told before a query of it can name a column that is gone (one that asks in between answers 409 dynamic.schema_changed)
        var removed = await ddl.RemoveColumnsInStepsAsync(
            command.Key, command.ColumnIds, (context, token) => runtime.BumpAsync(context, token), () => runtime.EnsureCurrentAsync(cancellationToken), cancellationToken);
        await runtime.EnsureCurrentAsync(cancellationToken);
        return removed;
    }

    public async Task<Result<IReadOnlyList<DynamicSchemaJobDto>>> HandleAsync(ListSchemaJobsQuery query, CancellationToken cancellationToken) =>
        (await Jobs().Where(j => query.Key == null || j.SchemaKey == query.Key).OrderByDescending(j => j.CreatedAt).Take(RecentJobs).ToListAsync(cancellationToken))
        .Select(ToDto).ToList();

    public async Task<Result<DynamicSchemaJobDto>> HandleAsync(GetSchemaJobQuery query, CancellationToken cancellationToken) =>
        await Jobs().SingleOrDefaultAsync(j => j.Id == query.Id, cancellationToken) is { } job
        && (job.UserId == currentUser.UserId || await permissions.IsGrantedAsync(DynamicEntitiesPermissions.Schemas.Manage, cancellationToken))
            ? ToDto(job)
            : Error.NotFound(SchemaStore.JobNotFoundCode, "There is no such job.");

    // a job has the tenant it was started in but no filter of its own (DynamicSchemaJob is not IMultiTenant): by hand
    private IQueryable<DynamicSchemaJob> Jobs()
    {
        var tenant = currentUser.TenantId;
        return db.Set<DynamicSchemaJob>().AsNoTracking().Where(j => j.TenantId == tenant);
    }

    internal static DynamicSchemaJobDto ToDto(DynamicSchemaJob job) =>
        new(job.Id, job.Kind, job.SchemaKey, job.Status, job.Total, job.Processed, job.Failed, job.Message, job.CreatedAt, job.StartedAt, job.FinishedAt);

    private async Task<Result<(DynamicSchema Schema, IReadOnlyList<DynamicColumn> Columns)>> UnusedAsync(string key, CancellationToken cancellationToken)
    {
        var loaded = await store.LoadAsync(key, null, tracked: false, cancellationToken);
        if (!loaded.IsSuccess)
        {
            return loaded.Error!;
        }

        var definitions = new List<DynamicSchemaDefinition>();
        foreach (var text in await db.Set<DynamicSchemaVersion>().AsNoTracking().Where(v => v.SchemaId == loaded.Value.Schema.Id).Select(v => v.Definition).ToListAsync(cancellationToken))
        {
            // which columns a version of a newer library uses is not known here
            var definition = SchemaStore.Normalise(text);
            if (!definition.IsSuccess)
            {
                return DynamicDefinitionRules.Newer;
            }

            definitions.Add(definition.Value);
        }

        return (loaded.Value.Schema, DynamicColumnPlan.Unused(loaded.Value.Columns, definitions));
    }

    private async Task<DynamicCheckContext> ContextAsync(StoredSchema stored, CancellationToken cancellationToken) => await store.ContextAsync(
        stored.Schema, stored.Columns, stored.OwnerPropertyId, await store.CountAsync(stored.Schema, null, cancellationToken) > 0, cancellationToken);

    private async Task<Result<DynamicSchemaDto>> DtoAsync(StoredSchema stored, DynamicSchemaDefinition? draft, CancellationToken cancellationToken) =>
        SchemaStore.ToDto(stored.Schema, draft, await store.CountAsync(stored.Schema, null, cancellationToken));

    // before the first publish a schema may say it takes the permissions of its owner and get the property for it later; publish asks again
    private static List<Error> Unpublished(IReadOnlyList<Error> errors) => [.. errors.Where(e => e.Code != DynamicDefinitionRules.OwnerMissing)];

    private static DynamicSchemaDefinition? Lenient(string? text)
    {
        try
        {
            return text is null ? null : DynamicDefinitionJson.Parse(text);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
