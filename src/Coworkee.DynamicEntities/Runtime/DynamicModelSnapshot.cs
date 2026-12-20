using Coworkee.Contracts.DynamicEntities;
using Coworkee.Core.Results;
using Coworkee.DynamicEntities.Domain;

namespace Coworkee.DynamicEntities.Runtime;

/// <summary>A published schema as the app works with it: its record type and what each version calls the members of that type.</summary>
public sealed class DynamicSetModel
{
    internal DynamicSetModel(
        DynamicSchema schema, IReadOnlyList<DynamicSchemaVersion> versions, Type clrType, string shapeHash, IReadOnlyDictionary<Guid, string> members,
        IReadOnlyList<DynamicColumn> columns, IReadOnlyDictionary<int, DynamicSchemaDefinition> definitions, string shape, IReadOnlyList<string> targets)
    {
        (Schema, Versions, ClrType, ShapeHash, Members, Columns, Definitions, Shape, Targets) = (schema, versions, clrType, shapeHash, members, columns, definitions, shape, targets);
        Names = NamesOf(columns, members, definitions);
    }

    public DynamicSchema Schema { get; }

    public IReadOnlyList<DynamicSchemaVersion> Versions { get; }

    public Type ClrType { get; }

    /// <summary>Equal hash, equal type: the members, their types, the attributes and the same of every schema the type has a navigation to.</summary>
    public string ShapeHash { get; }

    /// <summary>Column id to the member of <see cref="ClrType"/> (<see cref="DynamicColumnPlan.Members"/>).</summary>
    public IReadOnlyDictionary<Guid, string> Members { get; }

    /// <summary>The columns of the table (<see cref="DynamicSchema.Columns"/>).</summary>
    public IReadOnlyList<DynamicColumn> Columns { get; }

    internal IReadOnlyDictionary<int, DynamicSchemaDefinition> Definitions { get; }

    /// <summary>Per version: property name to member, names without regard to case (no two properties differ by case only).</summary>
    internal IReadOnlyDictionary<int, IReadOnlyDictionary<string, string>> Names { get; }

    /// <summary>What decides the type, without the schemas it refers to.</summary>
    internal string Shape { get; }

    /// <summary>The keys of the schemas the type has a navigation to.</summary>
    internal IReadOnlyList<string> Targets { get; }

    /// <exception cref="ArgumentOutOfRangeException">The schema has no such version.</exception>
    public DynamicSchemaDefinition Definition(int version) => Definitions.TryGetValue(version, out var definition)
        ? definition
        : throw new ArgumentOutOfRangeException(nameof(version), version, $"The schema '{Schema.Key}' has no version {version}.");

    /// <summary>
    /// The member of <see cref="ClrType"/> that holds the value of a property of <paramref name="version"/>: a reference its key (<c>OwnerId</c> for
    /// "belongs to"), money its amount, <c>NameCurrency</c> the currency. Null: the version has no such property, or it has no value in the record (files).
    /// </summary>
    public string? MemberOf(int version, string propertyName) => Names.GetValueOrDefault(version)?.GetValueOrDefault(propertyName);

    internal static IReadOnlyDictionary<int, IReadOnlyDictionary<string, string>> NamesOf(
        IReadOnlyList<DynamicColumn> columns, IReadOnlyDictionary<Guid, string> members, IReadOnlyDictionary<int, DynamicSchemaDefinition> definitions)
    {
        var byId = columns.ToDictionary(c => c.Id);
        var versions = new Dictionary<int, IReadOnlyDictionary<string, string>>();
        foreach (var (version, definition) in definitions)
        {
            var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var property in definition.Properties)
            {
                if (property.ColumnId is not { } id || !byId.TryGetValue(id, out var column))
                {
                    continue;
                }

                if (column.BelongsTo)
                {
                    names[property.Name] = nameof(DynamicRecord.OwnerId);
                }
                else if (members.TryGetValue(id, out var member))
                {
                    names[property.Name] = column.Type == DynamicPropertyType.Reference ? member + DynamicNames.KeySuffix : member;
                    if (column.Type == DynamicPropertyType.Money)
                    {
                        names[property.Name + DynamicNames.CurrencySuffix] = member + DynamicNames.CurrencySuffix;
                    }
                }
            }

            versions[version] = names;
        }

        return versions;
    }
}

/// <summary>
/// A schema the model could not be built from as it is stored: its definition is of a newer library (<see cref="DynamicDefinitionRules.Newer"/>) or
/// cannot be read or mapped (<see cref="DynamicDefinitionRules.DefinitionInvalid"/>). The snapshot has it as it was before when that still fits, else not at all.
/// </summary>
internal sealed record DynamicSetFailure(string Key, Error Error);

/// <summary>The published schemas of one generation with their record types. It never changes; a publish makes the next one.</summary>
public sealed class DynamicModelSnapshot
{
    private readonly Dictionary<Type, DynamicSetModel> _byType;

    internal DynamicModelSnapshot(long generation, IReadOnlyList<DynamicSetModel> sets) => (Generation, Sets, _byType) = (generation, sets, sets.ToDictionary(s => s.ClrType));

    public static DynamicModelSnapshot Empty { get; } = new(0, []);

    public long Generation { get; }

    /// <summary>Owners before the schemas that belong to them.</summary>
    public IReadOnlyList<DynamicSetModel> Sets { get; }

    internal IReadOnlyList<DynamicSetFailure> Failures { get; init; } = [];

    /// <summary>By schema key, else by entity set; without regard to case.</summary>
    public DynamicSetModel? Find(string keyOrSet) =>
        Sets.FirstOrDefault(s => string.Equals(s.Schema.Key, keyOrSet, StringComparison.OrdinalIgnoreCase))
        ?? Sets.FirstOrDefault(s => string.Equals(s.Schema.EntitySet, keyOrSet, StringComparison.OrdinalIgnoreCase));

    /// <summary>By the type itself: the type of an earlier shape of the same schema is not found.</summary>
    public DynamicSetModel? Find(Type clrType) => _byType.GetValueOrDefault(clrType);

    /// <summary>By the exact key, as a reference names its target.</summary>
    internal DynamicSetModel? ByKey(string key) => Sets.FirstOrDefault(s => s.Schema.Key == key);
}
