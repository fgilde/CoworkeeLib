using System.Runtime.CompilerServices;
using System.Text.Json;
using Coworkee.Client.Blazor.DynamicEntities.Api;
using Coworkee.Contracts;
using Coworkee.Contracts.DynamicEntities;

namespace Coworkee.Client.Blazor.DynamicEntities.Runtime;

/// <summary>A schema the user may see with the type of its rows.</summary>
public sealed record DynamicSet(DynamicSchemaDescriptionDto Schema, Type RowType)
{
    /// <summary>The version a row's values are named by: its own, the current one for a new row.</summary>
    public DynamicSchemaVersionDescriptionDto Version(int number) =>
        Schema.Versions.FirstOrDefault(v => v.Number == (number == 0 ? Schema.CurrentVersion : number)) ?? Schema.Versions[^1];

    /// <summary>
    /// The member of <see cref="RowType"/> that holds a value of a record of <paramref name="version"/>: by the name of a property (a reference:
    /// its key; "belongs to": <c>OwnerId</c>) or <c>NameCurrency</c> for the currency of money. Null: the version has no such value.
    /// </summary>
    public string? MemberOf(int version, string property)
    {
        var description = Version(version);
        if (description.Definition.Properties.FirstOrDefault(p => string.Equals(p.Name, property, StringComparison.OrdinalIgnoreCase)) is { } named)
        {
            return description.Members.GetValueOrDefault(named.Id);
        }

        return description.Definition.Properties.FirstOrDefault(p => p.Type == DynamicPropertyType.Money
                && string.Equals(p.Name + DynamicNames.CurrencySuffix, property, StringComparison.OrdinalIgnoreCase)) is { } money
            && description.Members.TryGetValue(money.Id, out var amount) ? amount + DynamicNames.CurrencySuffix : null;
    }
}

/// <summary>The records of the dynamic sets as rows: the row type of a set, and the values of a row by the names of its version's properties.</summary>
public sealed class DynamicEntitiesClient(DynamicSchemaStore store, DynamicRowTypes types, IDynamicEntitiesApi api)
{
    // the set a row type was made for last: a row knows its values' names through it
    private readonly ConditionalWeakTable<Type, DynamicSet> _sets = [];

    public DynamicSchemaStore Store => store;

    public IDynamicEntitiesApi Api => api;

    /// <summary>The set by its entity set or key as the store has it now; null: there is none, or the user may not see its records.</summary>
    public async Task<DynamicSet?> SetAsync(string set) => await store.FindAsync(set) is { } schema ? Of(schema) : null;

    /// <summary>The set of a schema the store answered.</summary>
    public DynamicSet Of(DynamicSchemaDescriptionDto schema)
    {
        var set = new DynamicSet(schema, types.For(schema));
        _sets.AddOrUpdate(set.RowType, set);
        return set;
    }

    /// <summary>The value of a property of the row's version (see <see cref="DynamicSet.MemberOf"/>); null also when the version has no such property.</summary>
    public object? Get(object row, string property) =>
        Member(row, property) is { } member ? row.GetType().GetProperty(member)?.GetValue(row) : null;

    /// <summary>Sets the value of a property of the row's version; a name the version does not have changes nothing.</summary>
    public void Set(object row, string property, object? value)
    {
        if (Member(row, property) is { } member && row.GetType().GetProperty(member) is { } target)
        {
            target.SetValue(row, value);
        }
    }

    /// <summary>The values of a row as a save sends them: by the property names of <paramref name="version"/>, in the JSON form of a record's value.</summary>
    public IReadOnlyDictionary<string, JsonElement> Values(object row, int version)
    {
        var set = SetOf(row);
        var values = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var property in set.Version(version).Definition.Properties)
        {
            foreach (var name in property.Type == DynamicPropertyType.Money ? [property.Name, property.Name + DynamicNames.CurrencySuffix] : new[] { property.Name })
            {
                if (set.MemberOf(version, name) is { } member && row.GetType().GetProperty(member) is { } source)
                {
                    values[name] = JsonSerializer.SerializeToElement(source.GetValue(row), source.PropertyType, CoworkeeJson.Web);
                }
            }
        }

        return values;
    }

    /// <summary>
    /// A row to edit: of <paramref name="record"/> with its values, or a new one on the current version with the defaults of its properties and
    /// <paramref name="ownerId"/> as the record it belongs to; on <paramref name="version"/> instead when its owner pins that one.
    /// </summary>
    public DynamicRow Row(DynamicSet set, DynamicRecordDto? record = null, Guid? ownerId = null, int? version = null)
    {
        _sets.AddOrUpdate(set.RowType, set);
        var row = (DynamicRow)Activator.CreateInstance(set.RowType)!;
        (row.Id, row.SchemaVersion, row.OwnerId, row.Display) = (record?.Id ?? Guid.Empty, record?.SchemaVersion ?? version ?? set.Schema.CurrentVersion, record?.OwnerId ?? ownerId, record?.Display);
        var values = record?.Values
            ?? set.Version(row.SchemaVersion).Definition.Properties.Where(p => p.Default is not null).ToDictionary(p => p.Name, p => p.Default!.Value);
        foreach (var (name, json) in values)
        {
            if (set.MemberOf(row.SchemaVersion, name) is { } member && set.RowType.GetProperty(member) is { } target && target.Name != nameof(DynamicRow.OwnerId))
            {
                try
                {
                    target.SetValue(row, json.Deserialize(target.PropertyType, CoworkeeJson.Web));
                }
                catch (Exception exception) when (exception is JsonException or FormatException or InvalidOperationException)
                {
                    // a default that is no value of the type any more: the input starts empty
                }
            }
        }

        return row;
    }

    private string? Member(object row, string property) => SetOf(row).MemberOf(((DynamicRow)row).SchemaVersion, property);

    private DynamicSet SetOf(object row) => _sets.TryGetValue(row.GetType(), out var set)
        ? set
        : throw new ArgumentException($"'{row.GetType()}' is no row of a set this client answered.", nameof(row));
}
