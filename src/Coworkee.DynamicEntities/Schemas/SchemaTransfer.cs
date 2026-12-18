using System.Text.Json;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Core.Results;
using Coworkee.Core.Security;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.DynamicEntities.Schemas;

/// <summary>
/// Schemas as a file and back (R17). A definition leaves and enters only as the text of <see cref="DynamicDefinitionJson"/>; column ids are those
/// of the installation that published and are never taken over: every imported version gets its columns from <see cref="DynamicColumnPlan.Plan"/>.
/// </summary>
internal sealed class SchemaTransfer(CoworkeeDbContext db, SchemaStore store, ICurrentUser currentUser)
    : IHandler<ExportSchemasQuery, Result<DynamicSchemaExport>>,
      IHandler<ImportSchemasCommand, Result<IReadOnlyList<DynamicSchemaImportResult>>>
{
    public async Task<Result<DynamicSchemaExport>> HandleAsync(ExportSchemasQuery query, CancellationToken cancellationToken)
    {
        var schemas = await db.Set<DynamicSchema>().AsNoTracking().Where(s => query.Keys.Count == 0 || query.Keys.Contains(s.Key)).OrderBy(s => s.Key).ToListAsync(cancellationToken);
        var items = new List<DynamicSchemaExportItem>();
        var skipped = query.Keys.Except(schemas.Select(s => s.Key)).Select(key => SchemaStore.Problem(SchemaStore.NotFound) with { Name = key }).ToList();
        foreach (var schema in schemas)
        {
            var versions = await db.Set<DynamicSchemaVersion>().AsNoTracking().Where(v => v.SchemaId == schema.Id).OrderBy(v => v.Number).ToListAsync(cancellationToken);
            try
            {
                // through Parse and Serialize: a definition of a newer library is refused there, and the file has the one form every reader knows
                items.Add(new(
                    SchemaStore.ToRequest(schema),
                    [.. versions.Select(v => new DynamicSchemaExportVersion(v.Number, Text(v.Definition), v.PublishedAt, v.Note))],
                    schema.Draft is null ? null : Text(schema.Draft)));
            }
            catch (JsonException exception)
            {
                // this schema is not in the file, the others are
                var error = exception is DynamicDefinitionNewerException ? DynamicDefinitionRules.Newer : SchemaStore.Invalid(exception.Message);
                skipped.Add(SchemaStore.Problem(error) with { Name = schema.Key });
            }
        }

        return new DynamicSchemaExport(DynamicSchemaExport.CurrentFormat, items, skipped);
    }

    public async Task<Result<IReadOnlyList<DynamicSchemaImportResult>>> HandleAsync(ImportSchemasCommand command, CancellationToken cancellationToken)
    {
        DynamicSchemaExport file;
        try
        {
            using var document = JsonDocument.Parse(command.Json);
            if (document.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.TryGetProperty("format", out var format)
                || format.ValueKind != JsonValueKind.Number || !format.TryGetInt32(out var number) || number != DynamicSchemaExport.CurrentFormat)
            {
                return Unreadable;
            }

            file = document.RootElement.Deserialize<DynamicSchemaExport>(DynamicDefinitionJson.Options)!;
            // an item that cannot be told apart from nothing is no part of an export: nothing of such a file is taken
            if (file?.Schemas is null || file.Schemas.Any(i => i?.Schema?.Key is null || i.Versions is null))
            {
                return Unreadable;
            }
        }
        catch (JsonException)
        {
            return Unreadable;
        }

        var results = new List<DynamicSchemaImportResult>();
        foreach (var item in Ordered(file.Schemas))
        {
            // one schema at a time, each committed by itself: one that fails stops none of the others
            db.ChangeTracker.Clear();
            var result = await ImportAsync(item, cancellationToken);
            results.Add(result.IsSuccess ? result.Value : new(item.Schema.Key, DynamicSchemaImportOutcome.Failed, 0, SchemaStore.Problem(result.Error!)));
        }

        db.ChangeTracker.Clear();
        return results;
    }

    private static readonly Error Unreadable = new(SchemaStore.ExportFormatCode, "This file is no export of schemas this version can read.", ErrorKind.Validation);

    private async Task<Result<DynamicSchemaImportResult>> ImportAsync(DynamicSchemaExportItem item, CancellationToken cancellationToken)
    {
        var key = item.Schema.Key;
        if (new SchemaRequestValidator().Validate(item.Schema) is { IsValid: false } invalid)
        {
            return Error.Validation("schema", invalid.Errors[0].ErrorMessage);
        }

        var incoming = item.Versions.OrderBy(v => v.Number).ToList();
        if (incoming.Where((v, i) => v.Number != i + 1).Any())
        {
            return SchemaStore.Invalid("The versions of a schema are numbered from 1 without a gap.");
        }

        if (!await db.Set<DynamicSchema>().AsNoTracking().AnyAsync(s => s.Key == key, cancellationToken))
        {
            return await CreateAsync(item, incoming, cancellationToken);
        }

        // read first, as every write: a schema of a newer library is left as it is
        var loaded = await store.LoadAsync(key, null, tracked: true, cancellationToken);
        if (!loaded.IsSuccess)
        {
            return loaded.Error!;
        }

        var existing = await db.Set<DynamicSchemaVersion>().AsNoTracking().Where(v => v.SchemaId == loaded.Value.Schema.Id).OrderBy(v => v.Number).ToListAsync(cancellationToken);
        var prefix = DynamicVersionDiff.IsPrefix([.. existing.Select(v => v.Definition)], [.. incoming.Select(v => v.Definition.GetRawText())]);
        if (!prefix.IsSuccess)
        {
            return prefix.Error!;
        }

        var continues = prefix.Value && existing.Count > 0;
        if (continues && incoming.Count == existing.Count)
        {
            return new DynamicSchemaImportResult(key, DynamicSchemaImportOutcome.Unchanged);
        }

        if (loaded.Value.Schema.ArchivedAt is not null)
        {
            // as a draft or a publish by hand: an archived schema gets neither
            return SchemaStore.Archived;
        }

        // a schema that was never published here has no history the file could continue: it went its own way
        if (!continues)
        {
            return await DraftAsync(loaded.Value, item, incoming, cancellationToken);
        }

        db.ChangeTracker.Clear();
        var appended = await store.PublishAsync<int>(async () =>
        {
            var stored = await store.LoadAsync(key, null, tracked: false, cancellationToken);
            if (!stored.IsSuccess)
            {
                return stored.Error!;
            }

            var schema = stored.Value.Schema;
            var has = await db.Set<DynamicSchemaVersion>().AsNoTracking().Where(v => v.SchemaId == schema.Id).OrderBy(v => v.Number).ToListAsync(cancellationToken);
            var rows = await VersionsAsync(
                schema, [.. incoming.Skip(has.Count)], stored.Value.Columns, stored.Value.OwnerPropertyId, await store.CountAsync(schema, null, cancellationToken) > 0, cancellationToken);
            return rows.IsSuccess ? (new Publication(schema, IsNew: false, has, rows.Value), rows.Value.Count) : rows.Error!;
        }, cancellationToken);
        return appended.IsSuccess ? new DynamicSchemaImportResult(key, DynamicSchemaImportOutcome.Appended, appended.Value) : appended.Error!;
    }

    private async Task<Result<DynamicSchemaImportResult>> CreateAsync(DynamicSchemaExportItem item, List<DynamicSchemaExportVersion> incoming, CancellationToken cancellationToken)
    {
        var draft = item.Draft is { } text ? Read(text) : incoming.Count == 0 ? Result<DynamicSchemaDefinition>.Success(DynamicSchemaDefinition.Empty) : null;
        if (draft is { IsSuccess: false })
        {
            return draft.Error!;
        }

        DynamicSchema New()
        {
            var schema = new DynamicSchema { Key = item.Schema.Key, EntitySet = item.Schema.EntitySet, Draft = draft is null ? null : DynamicDefinitionJson.Serialize(Plain(draft.Value)) };
            SchemaStore.Apply(schema, item.Schema);
            return schema;
        }

        if (incoming.Count == 0)
        {
            var schema = New();
            var errors = DynamicDefinitionRules.Check(draft!.Value, await store.ContextAsync(schema, [], null, false, cancellationToken));
            if (errors.Any(e => e.Code != DynamicDefinitionRules.OwnerMissing))
            {
                return SchemaStore.Combine([.. errors.Where(e => e.Code != DynamicDefinitionRules.OwnerMissing)]);
            }

            db.Add(schema);
            return await store.CommitAsync(hostsFollow: false, cancellationToken) is { } failed ? failed : new DynamicSchemaImportResult(schema.Key, DynamicSchemaImportOutcome.Created);
        }

        var created = await store.PublishAsync<int>(async () =>
        {
            var schema = New();
            var rows = await VersionsAsync(schema, incoming, [], null, false, cancellationToken);
            return rows.IsSuccess ? (new Publication(schema, IsNew: true, [], rows.Value), rows.Value.Count) : rows.Error!;
        }, cancellationToken);
        return created.IsSuccess ? new DynamicSchemaImportResult(item.Schema.Key, DynamicSchemaImportOutcome.Created, created.Value) : created.Error!;
    }

    // the file's current definition (its draft when it has no version) becomes the draft; nothing is published
    private async Task<Result<DynamicSchemaImportResult>> DraftAsync(StoredSchema stored, DynamicSchemaExportItem item, List<DynamicSchemaExportVersion> incoming, CancellationToken cancellationToken)
    {
        if ((incoming.LastOrDefault()?.Definition ?? item.Draft) is not { } text)
        {
            return new DynamicSchemaImportResult(stored.Schema.Key, DynamicSchemaImportOutcome.Unchanged);
        }

        var draft = Read(text);
        if (!draft.IsSuccess)
        {
            return draft.Error!;
        }

        var context = await store.ContextAsync(stored.Schema, stored.Columns, stored.OwnerPropertyId, await store.CountAsync(stored.Schema, null, cancellationToken) > 0, cancellationToken);
        if (DynamicDefinitionRules.Check(draft.Value, context) is { Count: > 0 } errors)
        {
            return SchemaStore.Combine(errors);
        }

        stored.Schema.Draft = DynamicDefinitionJson.Serialize(Plain(draft.Value));
        return await store.CommitAsync(hostsFollow: false, cancellationToken) is { } failed ? failed : new DynamicSchemaImportResult(stored.Schema.Key, DynamicSchemaImportOutcome.Draft);
    }

    /// <summary>
    /// The version rows for <paramref name="incoming"/>, one after the other as a publish of each would make them: checked by the rules against
    /// the columns the versions before gave the table, with columns of this installation. <paramref name="schema"/> gets the columns and the number.
    /// </summary>
    private async Task<Result<IReadOnlyList<DynamicSchemaVersion>>> VersionsAsync(
        DynamicSchema schema, IReadOnlyList<DynamicSchemaExportVersion> incoming, IReadOnlyList<DynamicColumn> columns, Guid? owner, bool hasRecords, CancellationToken cancellationToken)
    {
        var rows = new List<DynamicSchemaVersion>();
        foreach (var version in incoming)
        {
            var definition = Read(version.Definition);
            if (!definition.IsSuccess)
            {
                return definition.Error!;
            }

            if (DynamicDefinitionRules.Check(definition.Value, await store.ContextAsync(schema, columns, owner, hasRecords, cancellationToken)) is { Count: > 0 } errors)
            {
                return SchemaStore.Combine(errors);
            }

            var plan = DynamicColumnPlan.Plan(columns, definition.Value, version.Number);
            rows.Add(new DynamicSchemaVersion
            {
                SchemaId = schema.Id,
                Number = version.Number,
                Definition = DynamicDefinitionJson.Serialize(plan.Definition),
                PublishedAt = version.PublishedAt,
                // who published it elsewhere is nobody here
                PublishedBy = currentUser.UserId,
                Note = version.Note is { Length: > DynamicSchemaVersion.NoteLength } note ? note[..DynamicSchemaVersion.NoteLength] : version.Note,
            });
            (columns, owner) = (plan.Columns, plan.Definition.Properties.FirstOrDefault(p => p.Reference is { BelongsTo: true })?.Id);
        }

        (schema.Columns, schema.CurrentVersion) = (DynamicDefinitionJson.SerializeColumns(columns), incoming[^1].Number);
        return rows;
    }

    // a definition of a file, of the size a draft may have (SaveDraftValidator)
    private static Result<DynamicSchemaDefinition> Read(JsonElement text)
    {
        var definition = SchemaStore.Normalise(text.GetRawText());
        return definition.IsSuccess && (definition.Value.Properties.Count > SaveDraftValidator.Properties || definition.Value.Groups.Count > SaveDraftValidator.Groups)
            ? SchemaStore.Invalid($"A schema has at most {SaveDraftValidator.Properties} properties and {SaveDraftValidator.Groups} groups.")
            : definition;
    }

    // a draft names no columns: those are given by the publish, here
    private static DynamicSchemaDefinition Plain(DynamicSchemaDefinition definition) =>
        definition with { Properties = [.. definition.Properties.Select(p => p with { ColumnId = null })] };

    private static JsonElement Text(string stored)
    {
        using var document = JsonDocument.Parse(DynamicDefinitionJson.Serialize(DynamicDefinitionJson.Parse(stored)));
        return document.RootElement.Clone();
    }

    // a schema after the schemas of the file it refers to; what refers in a circle comes last, in the order of the file
    private static List<DynamicSchemaExportItem> Ordered(IReadOnlyList<DynamicSchemaExportItem> items)
    {
        var (pending, ordered) = (items.ToList(), new List<DynamicSchemaExportItem>());
        while (pending.Count > 0)
        {
            var keys = pending.Select(p => p.Schema.Key).ToHashSet(StringComparer.Ordinal);
            var next = pending.FirstOrDefault(p => !Targets(p).Any(t => t != p.Schema.Key && keys.Contains(t))) ?? pending[0];
            ordered.Add(next);
            pending.Remove(next);
        }

        return ordered;
    }

    private static IEnumerable<string> Targets(DynamicSchemaExportItem item)
    {
        foreach (var version in item.Versions)
        {
            if (version.Definition.ValueKind == JsonValueKind.Object && version.Definition.TryGetProperty("properties", out var properties) && properties.ValueKind == JsonValueKind.Array)
            {
                foreach (var property in properties.EnumerateArray())
                {
                    if (property.ValueKind == JsonValueKind.Object && property.TryGetProperty("reference", out var reference) && reference.ValueKind == JsonValueKind.Object
                        && reference.TryGetProperty("target", out var target) && target.ValueKind == JsonValueKind.String)
                    {
                        yield return target.GetString()!;
                    }
                }
            }
        }
    }
}
