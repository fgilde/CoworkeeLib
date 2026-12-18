using Coworkee.Contracts.DynamicEntities;
using Coworkee.Core.Results;
using Coworkee.DynamicEntities.Domain;

namespace Coworkee.DynamicEntities.Runtime;

/// <summary>A published schema as the app works with it: its record type and what each version calls the members of that type.</summary>
/// <param name="ShapeHash">Equal hash, equal type: the members, their types, the attributes and the same of every schema the type refers to.</param>
/// <param name="Members">Column id to the member of <paramref name="ClrType"/> (<see cref="DynamicColumnPlan.Members"/>).</param>
public sealed record DynamicSetModel(DynamicSchema Schema, IReadOnlyList<DynamicSchemaVersion> Versions, Type ClrType, string ShapeHash, IReadOnlyDictionary<Guid, string> Members)
{
    /// <summary>The columns of the table (<see cref="DynamicSchema.Columns"/>).</summary>
    public IReadOnlyList<DynamicColumn> Columns { get => field ??= DynamicDefinitionJson.ParseColumns(Schema.Columns); init; }

    internal IReadOnlyDictionary<int, DynamicSchemaDefinition> Definitions
    {
        get => field ??= Versions.ToDictionary(v => v.Number, v => DynamicDefinitionJson.Parse(v.Definition));
        init;
    }

    /// <exception cref="ArgumentOutOfRangeException">The schema has no such version.</exception>
    public DynamicSchemaDefinition Definition(int version) => Definitions.TryGetValue(version, out var definition)
        ? definition
        : throw new ArgumentOutOfRangeException(nameof(version), version, $"The schema '{Schema.Key}' has no version {version}.");

    /// <summary>
    /// The member of <see cref="ClrType"/> that holds the value of a property of <paramref name="version"/>: a reference its key (<c>OwnerId</c> for
    /// "belongs to"), money its amount, <c>NameCurrency</c> the currency. Null: the version has no such property, or it has no value in the record (files).
    /// </summary>
    public string? MemberOf(int version, string propertyName) => Names(version).GetValueOrDefault(propertyName);

    /// <summary>Property name to member for a version, names without regard to case (no two properties differ by case only).</summary>
    internal Dictionary<string, string> Names(int version)
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var property in Definition(version).Properties)
        {
            if (Columns.FirstOrDefault(c => c.Id == property.ColumnId) is not { } column)
            {
                continue;
            }

            if (column.BelongsTo)
            {
                names[property.Name] = nameof(DynamicRecord.OwnerId);
            }
            else if (Members.TryGetValue(column.Id, out var member))
            {
                names[property.Name] = column.Type == DynamicPropertyType.Reference ? member + DynamicNames.KeySuffix : member;
                if (column.Type == DynamicPropertyType.Money)
                {
                    names[property.Name + DynamicNames.CurrencySuffix] = member + DynamicNames.CurrencySuffix;
                }
            }
        }

        return names;
    }
}

/// <summary>A schema the model was built without: its definition is of a newer library (<see cref="DynamicDefinitionRules.Newer"/>) or cannot be read.</summary>
public sealed record DynamicSetFailure(string Key, Error Error);

/// <summary>The published schemas of one generation with their record types. It never changes; a publish makes the next one.</summary>
public sealed class DynamicModelSnapshot(long generation, IReadOnlyList<DynamicSetModel> sets)
{
    private readonly Dictionary<Type, DynamicSetModel> _byType = sets.ToDictionary(s => s.ClrType);

    public static DynamicModelSnapshot Empty { get; } = new(0, []);

    public long Generation { get; } = generation;

    /// <summary>Owners before the schemas that belong to them.</summary>
    public IReadOnlyList<DynamicSetModel> Sets { get; } = sets;

    /// <summary>The schemas left out; the others work without them (a reference to one is its key only).</summary>
    public IReadOnlyList<DynamicSetFailure> Failures { get; init; } = [];

    /// <summary>By schema key, else by entity set; without regard to case.</summary>
    public DynamicSetModel? Find(string keyOrSet) =>
        Sets.FirstOrDefault(s => string.Equals(s.Schema.Key, keyOrSet, StringComparison.OrdinalIgnoreCase))
        ?? Sets.FirstOrDefault(s => string.Equals(s.Schema.EntitySet, keyOrSet, StringComparison.OrdinalIgnoreCase));

    /// <summary>By the type itself: the type of an earlier shape of the same schema is not found.</summary>
    public DynamicSetModel? Find(Type clrType) => _byType.GetValueOrDefault(clrType);
}
