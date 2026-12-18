using Coworkee.Contracts.DynamicEntities;

namespace Coworkee.DynamicEntities.Runtime;

/// <summary>A property got a new column: its values can be converted from the column it had.</summary>
public sealed record DynamicConversion(Guid PropertyId, Guid FromColumn, Guid ToColumn);

/// <param name="Columns">The columns the table has after the publish: the applied ones as they were, then <paramref name="Added"/>.</param>
/// <param name="Definition">The definition to publish: every property has the id of its column (files: none).</param>
public sealed record DynamicColumnPlanResult(
    IReadOnlyList<DynamicColumn> Columns, DynamicSchemaDefinition Definition, IReadOnlyList<DynamicColumn> Added, IReadOnlyList<DynamicConversion> Conversions);

/// <summary>
/// Which columns a schema's table has (R9). A column belongs to one property for good (by the property's id), is never changed and never taken by
/// another property; what does not fit the column a property has gets a new one:
/// another type, another reference target, "belongs to" switched, or a text longer than the column (no column is ever altered).
/// </summary>
public static class DynamicColumnPlan
{
    /// <summary>The longest name of a column record: with <c>_&lt;n&gt;</c> and <c>Currency</c> behind it the name in the table stays within the 63 characters of PostgreSQL.</summary>
    public const int ColumnNameLength = 50;

    /// <summary>
    /// The columns for the next version. The column of a property comes from <paramref name="applied"/> by the property's id, the last one added for
    /// it; the <c>ColumnId</c> the definition brings is ignored and overwritten. The definition is changed with <c>with</c>: format and unknown members stay.
    /// </summary>
    /// <exception cref="ArgumentException">Two properties have one id, or one has none: they would share a column (<see cref="DynamicDefinitionRules.Check"/> refuses it before).</exception>
    public static DynamicColumnPlanResult Plan(IReadOnlyList<DynamicColumn> applied, DynamicSchemaDefinition next, int nextVersion)
    {
        if (next.Properties.Any(p => p.Id == Guid.Empty) || next.Properties.Select(p => p.Id).Distinct().Count() != next.Properties.Count)
        {
            throw new ArgumentException("Every property needs an id of its own: the id decides which column holds its values.", nameof(next));
        }

        // every name of the table, and the names of the column records: a new column takes none of them, in any casing
        var taken = new HashSet<string>(DynamicNames.Reserved, StringComparer.OrdinalIgnoreCase);
        taken.UnionWith(applied.SelectMany(column => DynamicNames.Columns(column).Append(column.Name)));
        var added = new List<DynamicColumn>();
        var conversions = new List<DynamicConversion>();
        var properties = new List<DynamicPropertyDefinition>(next.Properties.Count);
        foreach (var property in next.Properties)
        {
            if (property.Type == DynamicPropertyType.Files)
            {
                properties.Add(property with { ColumnId = null });
                continue;
            }

            var last = applied.Where(column => column.PropertyId == property.Id).OrderBy(column => column.SinceVersion).LastOrDefault();
            if (last is null || !Holds(last, property))
            {
                var column = new DynamicColumn(
                    Guid.CreateVersion7(), property.Id, Free(property, taken), property.Type, DynamicClrTypes.Length(property.Type, property.MaxLength), nextVersion,
                    property.Reference?.Target, property.Reference?.BelongsTo ?? false);
                added.Add(column);
                if (last is not null)
                {
                    conversions.Add(new(property.Id, last.Id, column.Id));
                }

                last = column;
            }

            properties.Add(property with { ColumnId = last.Id });
        }

        return new([.. applied, .. added], next with { Properties = properties }, added, conversions);
    }

    /// <summary>
    /// Column id to the member of the record type (R9): the name of the property of <paramref name="current"/> that uses the column; a column no
    /// property of it uses is <c>Name_Old</c>, <c>Name_Old2</c>, ... in the order of the columns, by the name its property has now, or by the column's own name once the
    /// property is gone. The members of the type follow with <see cref="DynamicNames.Members(string, DynamicPropertyType, bool)"/>. A "belongs to"
    /// column no property uses has no member: its values are in <c>OwnerId</c>.
    /// </summary>
    public static IReadOnlyDictionary<Guid, string> Members(IReadOnlyList<DynamicColumn> columns, DynamicSchemaDefinition current)
    {
        var used = current.Properties.Where(p => p.ColumnId is not null).GroupBy(p => p.ColumnId!.Value).ToDictionary(g => g.Key, g => g.First().Name);
        var names = current.Properties.GroupBy(p => p.Id).ToDictionary(g => g.Key, g => g.First().Name);
        var members = new Dictionary<Guid, string>();
        var old = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var column in columns)
        {
            if (used.TryGetValue(column.Id, out var name))
            {
                members[column.Id] = name;
            }
            else if (!column.BelongsTo)
            {
                // no property has an underscore, so only the old ones can meet each other
                var member = names.GetValueOrDefault(column.PropertyId, column.Name) + "_Old";
                for (var n = 2; !old.Add(members[column.Id] = n == 2 ? member : member + (n - 1).ToString(System.Globalization.CultureInfo.InvariantCulture)); n++)
                {
                }
            }
        }

        return members;
    }

    /// <summary>The columns no property of any of the versions uses: what "remove unused columns" may drop.</summary>
    public static IReadOnlyList<DynamicColumn> Unused(IReadOnlyList<DynamicColumn> columns, IEnumerable<DynamicSchemaDefinition> allVersions)
    {
        var used = allVersions.SelectMany(version => version.Properties).Select(p => p.ColumnId).ToHashSet();
        return [.. columns.Where(column => !used.Contains(column.Id))];
    }

    /// <summary>Whether the property's values fit the column as it is in the table.</summary>
    private static bool Holds(DynamicColumn column, DynamicPropertyDefinition property) =>
        column.Type == property.Type
        && column.BelongsTo == (property.Reference?.BelongsTo ?? false)
        && string.Equals(column.Target, property.Reference?.Target, StringComparison.OrdinalIgnoreCase)
        && (column.MaxLength is null || DynamicClrTypes.Length(property.Type, property.MaxLength) <= column.MaxLength);

    /// <summary>The property's name, or <c>Name_2</c>, <c>Name_3</c>, ... until neither it nor a column it gives is a name of the table.</summary>
    private static string Free(DynamicPropertyDefinition property, HashSet<string> taken)
    {
        var belongsTo = property.Reference?.BelongsTo ?? false;
        var start = property.Name.Length > ColumnNameLength ? property.Name[..ColumnNameLength] : property.Name;
        for (var n = 1; ; n++)
        {
            var name = n == 1 ? start : $"{start}_{n.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
            var names = DynamicNames.Columns(name, property.Type, belongsTo).Append(name).ToList();
            if (!names.Any(taken.Contains))
            {
                taken.UnionWith(names);
                return name;
            }
        }
    }
}
