using System.Text.Json;
using Coworkee.Application;
using Coworkee.Application.Messaging;
using Coworkee.Application.Setup;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Core.Results;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Coworkee.DynamicEntities.Schemas;

/// <summary>
/// The schemas declared in code (<see cref="DynamicEntitiesOptions"/>), published by the seed of the migrations, once per run and before the
/// seed contributors of a higher <see cref="Order"/>: a schema the database lacks is created and published (<see cref="DynamicSchemaSource.Code"/>);
/// one whose declaration changed gets a new version. A declared property that is gone from the code or has another type stops the seed: that
/// would cost values. Properties and groups the admin UI added stay. Runs without the seed's transaction: a publish has transactions of its own.
/// </summary>
internal sealed class CodeSchemaSync(
    IOptions<DynamicEntitiesOptions> options, CoworkeeDbContext db, IUnitOfWork unitOfWork, SchemaStore store, DynamicRuntime runtime, IDispatcher dispatcher)
    : ISeedContributor
{
    public const string DeclaredInCode = "dynamic.declared_in_code";

    private const string Note = "Declared in code";

    public int Order => -100;

    public SeedTarget Target => SeedTarget.Host;

    public bool InTransaction => false;

    /// <summary>
    /// The admin UI changes a schema declared in code: it may add properties and groups, but not remove or retype what the code declares
    /// (<see cref="DynamicSchemaBuilder.IsDeclared"/>). Null: allowed.
    /// </summary>
    public static Error? Check(DynamicSchemaDefinition current, DynamicSchemaDefinition draft)
    {
        const string message = "The property '{0}' is declared in code: it cannot be removed or get another type.";
        var errors = current.Properties.Where(p => DynamicSchemaBuilder.IsDeclared(p.Id) && draft.Properties.FirstOrDefault(d => d.Id == p.Id)?.Type != p.Type)
            .Select(p =>
            {
                var text = string.Format(System.Globalization.CultureInfo.InvariantCulture, message, p.Name);
                return new Error(DeclaredInCode, text, ErrorKind.Validation, new Dictionary<string, string[]>(StringComparer.Ordinal) { [p.Name] = [text] }, message, [p.Name]);
            }).ToList();
        return errors.Count == 0 ? null : SchemaStore.Combine(errors);
    }

    public async Task SeedAsync(SeedContext context, CancellationToken cancellationToken)
    {
        // the lists first: a schema's properties name them
        foreach (var list in options.Value.ValueLists)
        {
            await SyncAsync(list, cancellationToken);
        }

        foreach (var schema in options.Value.Schemas)
        {
            await SyncAsync(schema, cancellationToken);
        }
    }

    // the rows themselves, as the seed's own: what the code declares over what is stored, what the admin UI added stays
    private async Task SyncAsync(DynamicValueListBuilder code, CancellationToken cancellationToken)
    {
        if (DynamicNames.CheckSchema(code.Key) is not null)
        {
            throw new InvalidOperationException($"'{code.Key}' is no key for a value list: a capital letter, then letters and digits.");
        }

        var list = await db.Set<DynamicValueList>().SingleOrDefaultAsync(l => l.Key == code.Key, cancellationToken);
        if (list is null)
        {
            list = new DynamicValueList { Key = code.Key, Source = DynamicSchemaSource.Code };
            db.Add(list);
        }

        var attributes = ValueLists.ValueListHandlers.Attributes(list).Where(a => code.Attributes.All(c => c.Name != a.Name)).Concat(code.Attributes).ToList();
        var (titles, declared) = (JsonSerializer.Serialize(code.Titles, ValueLists.PeriodValues.Json), JsonSerializer.Serialize(attributes, ValueLists.PeriodValues.Json));
        if (list.Titles != titles || list.Attributes != declared)
        {
            (list.Titles, list.Attributes) = (titles, declared);
        }

        var ids = code.Values.Select(v => DynamicValueListBuilder.ValueId(code.Key, v.Label)).ToList();
        var stored = await db.Set<DynamicListValue>().Where(v => ids.Contains(v.Id)).ToDictionaryAsync(v => v.Id, cancellationToken);
        // a value an administrator added before code declared it has its own id: it is adopted (records keep pointing at it)
        var byLabel = (await db.Set<DynamicListValue>().Where(v => v.ListId == list.Id).ToListAsync(cancellationToken))
            .GroupBy(v => v.Label, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        foreach (var value in code.Values)
        {
            var id = DynamicValueListBuilder.ValueId(code.Key, value.Label);
            if (!stored.TryGetValue(id, out var row) && !byLabel.TryGetValue(value.Label, out row))
            {
                row = new DynamicListValue(id) { ListId = list.Id, Label = value.Label };
                db.Add(row);
            }

            var kept = ValueLists.ValueListHandlers.ReadAttributes(row.Attributes).Where(a => !value.Attributes.ContainsKey(a.Key)).Concat(value.Attributes).ToDictionary();
            var (text, aliases, attributeText) = (JsonSerializer.Serialize(value.Titles, ValueLists.PeriodValues.Json), JsonSerializer.Serialize(value.Aliases, ValueLists.PeriodValues.Json),
                JsonSerializer.Serialize(kept, ValueLists.PeriodValues.Json));
            if (row.Titles != text || row.Aliases != aliases || row.Attributes != attributeText || row.ValidFrom != value.ValidFrom || row.ValidTo != value.ValidTo || row.Order != value.Order)
            {
                (row.Titles, row.Aliases, row.Attributes, row.ValidFrom, row.ValidTo, row.Order) = (text, aliases, attributeText, value.ValidFrom, value.ValidTo, value.Order);
            }
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    private async Task SyncAsync(DynamicSchemaBuilder code, CancellationToken cancellationToken)
    {
        var key = code.Key;
        var declared = code.Definition();
        await runtime.EnsureCurrentAsync(cancellationToken);
        if (await db.Set<DynamicSchema>().AsNoTracking().AnyAsync(s => s.Key == key, cancellationToken) is false)
        {
            Ok(key, await dispatcher.SendAsync(new CreateSchemaCommand(code.Request(null)), cancellationToken));
            var created = await db.Set<DynamicSchema>().SingleAsync(s => s.Key == key, cancellationToken);
            created.Source = DynamicSchemaSource.Code;
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await PublishAsync(key, declared, cancellationToken);
            return;
        }

        var loaded = await store.LoadAsync(key, null, tracked: false, cancellationToken);
        Ok(key, loaded);
        var stored = loaded.Value;
        if (stored.Schema.Source != DynamicSchemaSource.Code)
        {
            throw new InvalidOperationException($"The schema '{key}' declared in code exists already, made in the admin UI. Give the one in code a key of its own.");
        }

        // nothing is written before the declaration is found to keep every value
        var current = stored.CurrentDefinition ?? stored.Draft ?? DynamicSchemaDefinition.Empty;
        var merged = Merge(current, declared);
        if (Check(current, merged) is { } breaking)
        {
            throw new InvalidOperationException(
                $"The schema '{key}' declared in code removes or retypes what its records have: {string.Join(" ", breaking.Details!.SelectMany(d => d.Value))} Keep the property, or declare a new one.");
        }

        var request = code.Request(SchemaStore.ToRequest(stored.Schema));
        if (Json(request) != Json(SchemaStore.ToRequest(stored.Schema)))
        {
            Ok(key, await dispatcher.SendAsync(new UpdateSchemaCommand(key, request), cancellationToken));
        }

        if (stored.Schema.CurrentVersion == 0 || DynamicDefinitionJson.Serialize(merged) != DynamicDefinitionJson.Serialize(current))
        {
            await PublishAsync(key, merged, cancellationToken);
        }
    }

    private async Task PublishAsync(string key, DynamicSchemaDefinition definition, CancellationToken cancellationToken)
    {
        // a change of titles or order only is applied to the current version at once, with no draft left to publish
        var saved = Ok(key, await dispatcher.SendAsync(new SaveDraftCommand(key, definition), cancellationToken));
        if (saved.Value.Draft is not null)
        {
            Ok(key, await dispatcher.SendAsync(new PublishSchemaCommand(key, Note, []), cancellationToken));
        }
    }

    /// <summary>
    /// The current definition with the code's over it: declared properties and groups as the code says (one the code no longer declares is left
    /// out, which <see cref="Check"/> refuses), what the UI added where it is.
    /// </summary>
    private static DynamicSchemaDefinition Merge(DynamicSchemaDefinition current, DynamicSchemaDefinition code)
    {
        var properties = current.Properties.Where(p => !DynamicSchemaBuilder.IsDeclared(p.Id) || code.Properties.Any(c => c.Id == p.Id))
            .Select(p => code.Properties.FirstOrDefault(c => c.Id == p.Id) is { } c ? c with { ColumnId = p.ColumnId } : p).ToList();
        properties.AddRange(code.Properties.Where(c => current.Properties.All(p => p.Id != c.Id)));
        var groups = current.Groups.Select(g => code.Groups.FirstOrDefault(c => c.Name == g.Name) ?? g).ToList();
        groups.AddRange(code.Groups.Where(c => current.Groups.All(g => g.Name != c.Name)));
        return current with { Groups = groups, Properties = properties };
    }

    private static T Ok<T>(string key, T result)
        where T : Result => result.IsSuccess
        ? result
        : throw new InvalidOperationException($"The schema '{key}' declared in code cannot be published: {result.Error!.Message} {string.Join(" ", result.Error.Details?.SelectMany(d => d.Value) ?? [])}");

    private static string Json(SchemaRequest request) => JsonSerializer.Serialize(request, DynamicDefinitionJson.Options);
}
