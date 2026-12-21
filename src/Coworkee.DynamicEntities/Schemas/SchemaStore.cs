using System.Text.Json;
using Coworkee.Application;
using Coworkee.Application.Authorization;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Core;
using Coworkee.Core.Results;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Persistence;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.DynamicEntities.ValueLists;
using Coworkee.Infrastructure.Persistence;
using Coworkee.OData;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;

namespace Coworkee.DynamicEntities.Schemas;

/// <summary>A stored schema as a write works with it: read and found to be of this library.</summary>
/// <param name="Current">The row of the current version; null before the first publish.</param>
internal sealed record StoredSchema(
    DynamicSchema Schema, DynamicSchemaVersion? Current, DynamicSchemaDefinition? CurrentDefinition, DynamicSchemaDefinition? Draft, IReadOnlyList<DynamicColumn> Columns)
{
    /// <summary>The property the records belong to by the current version.</summary>
    public Guid? OwnerPropertyId => CurrentDefinition?.Properties.FirstOrDefault(p => p.Type == DynamicPropertyType.Reference && p.Reference is { BelongsTo: true })?.Id;
}

/// <summary>
/// What every use case of the schema administration shares: reading a schema so that nothing of a newer library is ever written over, what the
/// rules are checked against, counting records, and the two ways a change is committed.
/// </summary>
/// <remarks>
/// A change of a schema is committed here and not by the pipeline's save, for two reasons. The answer carries the concurrency token of the stored
/// row, which exists only after the save. And a change the hosts work with (a published schema, a version) raises the generation in the same
/// transaction: raised before, a host could follow to the new number and read the old rows; raised after, a crash in between leaves the hosts
/// on the old schemas for good. The save the pipeline does afterwards finds nothing left.
/// </remarks>
internal sealed class SchemaStore(
    CoworkeeDbContext db, IUnitOfWork unitOfWork, DynamicRuntime runtime, DynamicSchemaCatalog catalog, DynamicDdl ddl, ODataEntityRegistry registry,
    IEnumerable<IEntitySetNameReservation> reservations, IPermissionDefinitionManager permissions)
{
    public const string ArchivedCode = "dynamic.archived";

    public const string NoDraftCode = "dynamic.no_draft";

    public const string NameFixedCode = "dynamic.name_fixed";

    public const string OwnerInUseCode = "dynamic.owner_in_use";

    public const string ExportFormatCode = "dynamic.export_format";

    public const string JobNotFoundCode = "dynamic.job_not_found";

    /// <summary>The code the library answers every lost update with.</summary>
    public const string ConflictCode = "concurrency.conflict";

    /// <summary>How often a publish follows the schemas and tries again when another host published meanwhile.</summary>
    private const int Attempts = 3;

    public static readonly Error NotFound = Error.NotFound(DynamicDdl.SchemaNotFound, "There is no such schema.");

    public static readonly Error Changed = Error.Conflict(ConflictCode, "The schema was changed by someone else meanwhile. Load it again.");

    public static readonly Error Archived = Error.Conflict(ArchivedCode, "The schema is archived. Restore it first.");

    public static readonly Error NoDraft = Error.Conflict(NoDraftCode, "There is nothing to publish: the schema has no draft.");

    /// <summary>
    /// The schema for a write, tracked. Fails when there is none, when <paramref name="token"/> is not the stored one, and with
    /// <see cref="DynamicDefinitionRules.Newer"/> when its draft, its current version or its columns are of a newer library or cannot be read:
    /// nothing this library cannot read is ever written over.
    /// </summary>
    public async Task<Result<StoredSchema>> LoadAsync(string key, uint? token, bool tracked, CancellationToken cancellationToken)
    {
        var schemas = tracked ? db.Set<DynamicSchema>() : db.Set<DynamicSchema>().AsNoTracking();
        if (await schemas.SingleOrDefaultAsync(s => s.Key == key, cancellationToken) is not { } schema)
        {
            return NotFound;
        }

        if (token is { } seen && seen != schema.Version)
        {
            return Changed;
        }

        var versions = tracked ? db.Set<DynamicSchemaVersion>() : db.Set<DynamicSchemaVersion>().AsNoTracking();
        var current = schema.CurrentVersion == 0 ? null : await versions.SingleOrDefaultAsync(v => v.SchemaId == schema.Id && v.Number == schema.CurrentVersion, cancellationToken);
        return Read(schema, current);
    }

    public static Result<StoredSchema> Read(DynamicSchema schema, DynamicSchemaVersion? current)
    {
        try
        {
            var definition = current is null ? null : DynamicDefinitionJson.Parse(current.Definition);
            var draft = schema.Draft is null ? null : DynamicDefinitionJson.Parse(schema.Draft);
            // a published schema without the row of its version is not one this library wrote
            return (definition?.IsNewer ?? schema.CurrentVersion > 0) || (draft?.IsNewer ?? false)
                ? DynamicDefinitionRules.Newer
                : new StoredSchema(schema, current, definition, draft, DynamicDefinitionJson.ParseColumns(schema.Columns));
        }
        catch (JsonException)
        {
            return DynamicDefinitionRules.Newer;
        }
    }

    /// <summary>
    /// A definition as a request brought it, in the form it is stored in: what the binding of a request does not ask for (ids, names, null
    /// elements, a format of a newer library) is asked for here.
    /// </summary>
    public static Result<DynamicSchemaDefinition> Normalise(DynamicSchemaDefinition? definition)
    {
        try
        {
            return definition is null
                ? Invalid("There is no definition.")
                : DynamicDefinitionJson.Parse(DynamicDefinitionJson.Serialize(definition));
        }
        catch (DynamicDefinitionNewerException)
        {
            return DynamicDefinitionRules.Newer;
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException or InvalidOperationException or NullReferenceException)
        {
            return Invalid(exception.Message);
        }
    }

    /// <summary>A definition out of a text (an import).</summary>
    public static Result<DynamicSchemaDefinition> Normalise(string text)
    {
        try
        {
            var read = DynamicDefinitionJson.Parse(text);
            return read.IsNewer ? DynamicDefinitionRules.Newer : read;
        }
        catch (DynamicDefinitionNewerException)
        {
            return DynamicDefinitionRules.Newer;
        }
        catch (JsonException exception)
        {
            return Invalid(exception.Message);
        }
    }

    public static Error Invalid(string reason) => new(DynamicDefinitionRules.DefinitionInvalid, $"The text is no definition of a schema: {reason}", ErrorKind.Validation);

    /// <summary>One error for all of them: the code and the message of the first, and every message under the name it is about.</summary>
    public static Error Combine(IReadOnlyList<Error> errors) => errors.Count == 1
        ? errors[0]
        : errors[0] with
        {
            Details = errors.SelectMany(e => e.Details ?? new Dictionary<string, string[]> { [e.Code] = [e.Message] })
                .GroupBy(d => d.Key, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.SelectMany(d => d.Value).ToArray(), StringComparer.Ordinal),
        };

    public static IReadOnlyList<DynamicProblemDto> Problems(IEnumerable<Error> errors) => [.. errors.Select(Problem)];

    public static DynamicProblemDto Problem(Error error) => new(error.Code, error.Message, error.Details?.Keys.FirstOrDefault());

    /// <summary>
    /// What the rules check <paramref name="schema"/> against (its names and modes as they are now on the object, stored or not): everything
    /// <see cref="DynamicCheckContext"/> asks for, read from the database and the app.
    /// </summary>
    public async Task<DynamicCheckContext> ContextAsync(DynamicSchema schema, IReadOnlyList<DynamicColumn> columns, Guid? ownerPropertyId, bool hasRecords, CancellationToken cancellationToken)
    {
        var others = await db.Set<DynamicSchema>().AsNoTracking().Where(s => s.Id != schema.Id)
            .Select(s => new { s.Id, s.Key, s.EntitySet, s.CurrentVersion, s.Draft }).ToListAsync(cancellationToken);
        var compiled = registry.Entities.Where(e => !typeof(DynamicRecord).IsAssignableFrom(e.EntityType)).Select(e => e.EntitySet).ToList();
        return new DynamicCheckContext(
            schema.Key, schema.EntitySet,
            others.Select(o => o.Key).ToHashSet(StringComparer.OrdinalIgnoreCase),
            others.Select(o => o.EntitySet).ToHashSet(StringComparer.OrdinalIgnoreCase),
            db.Model.GetEntityTypes().Select(t => t.ClrType.Name).ToHashSet(StringComparer.OrdinalIgnoreCase),
            // a reference needs a table to point to: published schemas, the schema itself, and the sets of the app's code
            others.Where(o => o.CurrentVersion > 0).Select(o => o.Key).Append(schema.Key).Concat(compiled).ToHashSet(StringComparer.Ordinal),
            permissions.All.Select(p => p.Name).ToHashSet(StringComparer.Ordinal))
        {
            CompiledEntitySets = compiled.ToHashSet(StringComparer.OrdinalIgnoreCase),
            ReservedNames = DynamicDefinitionRules.Reserved(reservations, schema.Key, schema.EntitySet),
            OwnerKeys = await OwnerKeysAsync(schema.Id, cancellationToken),
            AppliedColumns = columns,
            CurrentOwnerPropertyId = ownerPropertyId,
            HasRecords = hasRecords,
            GroupingStyle = schema.GroupingStyle,
            PermissionMode = schema.PermissionMode,
            Source = schema.Source,
            DisplayTemplate = schema.DisplayTemplate,
            // of the schemas as this host serves them: what the display of a record must not take from a record it refers to
            RestrictedMembers = runtime.Current.Sets.Where(s => s.Definitions.ContainsKey(s.Schema.CurrentVersion))
                .ToDictionary(s => s.Schema.Key, s => DynamicDefinitionRules.Restricted(s.Definition(s.Schema.CurrentVersion)), StringComparer.Ordinal),
            // what formulas may read: the other published schemas as this host serves them, the value lists and the constants
            Definitions = runtime.Current.Sets.Where(s => s.Schema.Key != schema.Key && s.Definitions.ContainsKey(s.Schema.CurrentVersion))
                .ToDictionary(s => s.Schema.Key, s => s.Definition(s.Schema.CurrentVersion), StringComparer.Ordinal),
            EntitySetKeys = runtime.Current.Sets.ToDictionary(s => s.Schema.EntitySet, s => s.Schema.Key, StringComparer.OrdinalIgnoreCase),
            ValueLists = (await db.Set<DynamicValueList>().AsNoTracking().Select(l => new { l.Key, l.Attributes }).ToListAsync(cancellationToken))
                .ToDictionary(l => l.Key, l => ValueListHandlers.Json<List<DynamicListAttribute>>(l.Attributes) as IReadOnlyList<DynamicListAttribute> ?? [], StringComparer.Ordinal),
            Constants = (await db.Set<DynamicConstant>().AsNoTracking().Select(c => c.Name).ToListAsync(cancellationToken)).ToHashSet(StringComparer.OrdinalIgnoreCase),
        };
    }

    /// <summary>Per schema (but <paramref name="except"/>) that belongs to one: its key and the key of its owner, by its current version, else its draft.</summary>
    public async Task<IReadOnlyDictionary<string, string>> OwnerKeysAsync(Guid except, CancellationToken cancellationToken)
    {
        var schemas = await db.Set<DynamicSchema>().AsNoTracking().Where(s => s.Id != except).Select(s => new { s.Id, s.Key, s.CurrentVersion, s.Draft }).ToListAsync(cancellationToken);
        var current = await (from version in db.Set<DynamicSchemaVersion>().AsNoTracking()
                             join schema in db.Set<DynamicSchema>().AsNoTracking() on version.SchemaId equals schema.Id
                             where version.Number == schema.CurrentVersion
                             select new { schema.Id, version.Definition }).ToDictionaryAsync(v => v.Id, v => v.Definition, cancellationToken);
        var owners = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var schema in schemas)
        {
            try
            {
                if ((current.GetValueOrDefault(schema.Id) ?? schema.Draft) is { } text
                    && DynamicDefinitionJson.Parse(text).Properties.FirstOrDefault(p => p.Reference is { BelongsTo: true }) is { } owner)
                {
                    owners[schema.Key] = owner.Reference!.Target;
                }
            }
            catch (JsonException)
            {
                // a schema this library cannot read belongs to nothing it knows of
            }
        }

        return owners;
    }

    /// <summary>
    /// The records in the table of a schema, of every tenant and the deleted ones too (a deleted record may come back); with
    /// <paramref name="column"/> only those that have a value there. 0 before the first publish: there is no table.
    /// </summary>
    public async Task<long> CountAsync(DynamicSchema schema, string? column, CancellationToken cancellationToken)
    {
        if (schema.CurrentVersion == 0)
        {
            return 0;
        }

        // names of the model: an entity set and a column are a capital letter, then letters, digits and underscores
        var sql = db.GetService<ISqlGenerationHelper>();
        var (table, tableSchema) = DynamicEntitiesDbContext.Table(schema.EntitySet, db.Database.IsSqlite());
        var where = column is null ? string.Empty : $" WHERE {sql.DelimitIdentifier(column)} IS NOT NULL";
#pragma warning disable EF1002
        return await db.Database.SqlQueryRaw<long>($"SELECT CAST(COUNT(*) AS bigint) AS {sql.DelimitIdentifier("Value")} FROM {sql.DelimitIdentifier(table, tableSchema)}{where}")
            .SingleAsync(cancellationToken);
#pragma warning restore EF1002
    }

    /// <summary>The records of the schema per tenant, deleted ones too: what a deletion for good takes from each.</summary>
    public async Task<IReadOnlyDictionary<Guid, long>> CountPerTenantAsync(DynamicSchema schema, CancellationToken cancellationToken)
    {
        if (schema.CurrentVersion == 0)
        {
            return new Dictionary<Guid, long>();
        }

        var sql = db.GetService<ISqlGenerationHelper>();
        var (table, tableSchema) = DynamicEntitiesDbContext.Table(schema.EntitySet, db.Database.IsSqlite());
        var tenant = sql.DelimitIdentifier(nameof(DynamicRecord.TenantId));
#pragma warning disable EF1002
        var rows = await db.Database.SqlQueryRaw<TenantCount>(
                $"SELECT {tenant} AS {sql.DelimitIdentifier(nameof(TenantCount.TenantId))}, CAST(COUNT(*) AS bigint) AS {sql.DelimitIdentifier(nameof(TenantCount.Count))} FROM {sql.DelimitIdentifier(table, tableSchema)} GROUP BY {tenant}")
            .ToListAsync(cancellationToken);
#pragma warning restore EF1002
        return rows.ToDictionary(r => r.TenantId, r => r.Count);
    }

    internal sealed class TenantCount
    {
        public Guid TenantId { get; set; }

        public long Count { get; set; }
    }

    /// <summary>
    /// Saves what the handler changed; with <paramref name="hostsFollow"/> the generation rises in the same transaction and this host follows
    /// before the caller answers. A row someone else changed meanwhile is <see cref="Changed"/>.
    /// </summary>
    public async Task<Error?> CommitAsync(bool hostsFollow, CancellationToken cancellationToken)
    {
        try
        {
            if (!hostsFollow)
            {
                await unitOfWork.SaveChangesAsync(cancellationToken);
                return null;
            }

            await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
            {
                await unitOfWork.SaveChangesAsync(cancellationToken);
                await runtime.BumpAsync(db, cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
        }
        catch (ConcurrencyConflictException)
        {
            db.ChangeTracker.Clear();
            return Changed;
        }
        catch (DbUpdateException exception) when (DynamicDdl.Duplicate(exception) is not null)
        {
            // two requests took the same key or entity set at once: both passed the rules, and the index of the schemas refused the second
            db.ChangeTracker.Clear();
            return new Error(DynamicDefinitionRules.NameTaken, "The key or the entity set is taken already.", ErrorKind.Validation);
        }

        await runtime.EnsureCurrentAsync(cancellationToken);
        return null;
    }

    /// <summary>
    /// Publishes versions of one schema: the tables get what they lack, and the rows are written with the generation, all in the one transaction
    /// of <see cref="DynamicDdl.ApplyAsync"/> (it must find none open). The candidate is built at the generation this host is on; when another host
    /// published meanwhile (<see cref="DynamicDdl.Stale"/>) <paramref name="attempt"/> runs again after this host followed, from what is stored then.
    /// On success this host serves the schema before the caller answers.
    /// </summary>
    /// <param name="attempt">Reads the schema and decides what to publish; null rows: nothing is to be done.</param>
    public async Task<Result<T>> PublishAsync<T>(Func<Task<Result<(Publication Rows, T Answer)>>> attempt, CancellationToken cancellationToken)
    {
        Error? stale = null;
        for (var i = 0; i < Attempts; i++)
        {
            // before the plan: a candidate built from schemas that are behind is refused anyway
            await runtime.EnsureCurrentAsync(cancellationToken);
            var prepared = await attempt();
            if (!prepared.IsSuccess)
            {
                return prepared.Error!;
            }

            var (rows, answer) = prepared.Value;
            var result = await ApplyAsync(rows, cancellationToken);
            if (result.IsSuccess)
            {
                await runtime.EnsureCurrentAsync(cancellationToken);
                return answer;
            }

            if (result.Error!.Code != DynamicDdl.Stale)
            {
                return result.Error;
            }

            stale = result.Error;
        }

        return stale!;
    }

    private async Task<Result> ApplyAsync(Publication rows, CancellationToken cancellationToken)
    {
        var (schema, key) = (rows.Schema, rows.Schema.Key);
        var published = (await catalog.PublishedAsync(cancellationToken)).Where(p => p.Schema.Key != key)
            .Append((schema, (IReadOnlyList<DynamicSchemaVersion>)[.. rows.Existing, .. rows.Added])).ToList();
        var current = runtime.Current;
        var candidate = DynamicTypeBuilder.Build(published, current, current.Generation);
        // the version row and the generation would say more than the model
        if (DynamicDdl.Refused(candidate, key) is { } refused)
        {
            return refused;
        }

        try
        {
            return await ddl.ApplyAsync(await ddl.PlanAsync(current, candidate, cancellationToken), key, async context =>
            {
                if (rows.IsNew)
                {
                    context.Add(schema);
                }
                else
                {
                    // the stored row, changed where the publish changes it: the audit trail shows what changed, and whoever changed the
                    // schema since it was read makes this a conflict
                    var row = await context.Set<DynamicSchema>().SingleAsync(s => s.Id == schema.Id, cancellationToken);
                    context.Entry(row).Property(s => s.Version).OriginalValue = schema.Version;
                    (row.Columns, row.CurrentVersion, row.Draft) = (schema.Columns, schema.CurrentVersion, schema.Draft);
                }

                context.AddRange(rows.Added);
                if (rows.Job is not null)
                {
                    context.Add(rows.Job);
                }

                await runtime.BumpAsync(context, cancellationToken);
            }, cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            return Changed;
        }
        catch (DynamicNotAdditiveException exception)
        {
            // the tables would lose something: never run, whatever led here
            return Error.Conflict(DynamicDdl.Failed, exception.Message);
        }
    }

    public static DynamicSchemaDto ToDto(DynamicSchema schema, DynamicSchemaDefinition? draft, long? records = null) => new(
        schema.Id, schema.Key, schema.EntitySet, Json<Dictionary<string, string>>(schema.Titles) ?? [], schema.Icon, schema.DisplayTemplate, schema.GroupingStyle,
        schema.PermissionMode, schema.Source, schema.Webhooks, schema.Documents, schema.LocalCopies, schema.Search, schema.History,
        Json<JsonElement?>(schema.ListDefaults), schema.TenantIds is null ? null : Json<List<Guid>>(schema.TenantIds) ?? [], schema.Feature, draft,
        schema.CurrentVersion, schema.ArchivedAt, schema.CreatedAt, schema.ModifiedAt, schema.Version, records);

    public static DynamicSchemaVersionDto ToDto(DynamicSchemaVersion version, DynamicSchemaDefinition definition) =>
        new(version.Number, definition, version.PublishedAt, version.PublishedBy, version.Note);

    public static SchemaRequest ToRequest(DynamicSchema schema)
    {
        var dto = ToDto(schema, null);
        return new(dto.Key, dto.EntitySet, dto.Titles, dto.Icon, dto.DisplayTemplate, dto.GroupingStyle, dto.PermissionMode, dto.Webhooks, dto.Documents, dto.LocalCopies,
            dto.Search, dto.History, dto.ListDefaults, dto.TenantIds, dto.Feature);
    }

    /// <summary>What a request says about a schema, onto the schema; key and entity set are the caller's decision.</summary>
    public static void Apply(DynamicSchema schema, SchemaRequest request)
    {
        schema.Titles = JsonSerializer.Serialize(request.Titles, DynamicDefinitionJson.Options);
        (schema.Icon, schema.DisplayTemplate, schema.Feature) = (request.Icon, request.DisplayTemplate, request.Feature);
        (schema.GroupingStyle, schema.PermissionMode) = (request.GroupingStyle, request.PermissionMode);
        (schema.Webhooks, schema.Documents, schema.LocalCopies, schema.Search, schema.History) = (request.Webhooks, request.Documents, request.LocalCopies, request.Search, request.History);
        schema.ListDefaults = request.ListDefaults is { ValueKind: not (JsonValueKind.Null or JsonValueKind.Undefined) } list ? list.GetRawText() : null;
        schema.TenantIds = request.TenantIds is null ? null : JsonSerializer.Serialize(request.TenantIds, DynamicDefinitionJson.Options);
    }

    // what cannot be read shows as nothing: the page of the schemas opens whatever a column holds
    private static T? Json<T>(string? text)
    {
        try
        {
            return text is null ? default : JsonSerializer.Deserialize<T>(text, DynamicDefinitionJson.Options);
        }
        catch (JsonException)
        {
            return default;
        }
    }
}

/// <summary>The rows of a publish.</summary>
/// <param name="Schema">
/// Not tracked, as it is after the publish (columns, current version, draft); <see cref="DynamicSchema.Version"/> is the token it was read with.
/// </param>
/// <param name="Existing">The versions it has.</param>
/// <param name="Added">The versions it gets.</param>
internal sealed record Publication(DynamicSchema Schema, bool IsNew, IReadOnlyList<DynamicSchemaVersion> Existing, IReadOnlyList<DynamicSchemaVersion> Added, DynamicSchemaJob? Job = null);
