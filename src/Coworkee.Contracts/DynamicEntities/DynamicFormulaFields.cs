using Coworkee.Contracts.Data;

namespace Coworkee.Contracts.DynamicEntities;

/// <summary>A schema as a formula reads it: its key, its set and the definition that applies.</summary>
public sealed record DynamicFormulaSchema(string Key, string EntitySet, DynamicSchemaDefinition Definition);

/// <summary>
/// The names a formula over the records of a schema may read (<see cref="FormulaFieldDto"/>): its properties, the records they refer to up to
/// <see cref="MostNavigations"/> steps, the record it belongs to as <c>owner</c> and the records that belong to it (<c>children("Set")</c>).
/// The server and the schema editor use the same rules.
/// </summary>
public static class DynamicFormulaFields
{
    /// <summary>The most references one path follows.</summary>
    public const int MostNavigations = 3;

    /// <param name="others">The other schemas (references, owner and children are looked up among them).</param>
    /// <param name="readable">Whether the reader may read a property; null: every property.</param>
    public static IReadOnlyList<FormulaFieldDto> Of(DynamicFormulaSchema schema, IEnumerable<DynamicFormulaSchema> others, Func<DynamicPropertyDefinition, bool>? readable = null)
    {
        var all = others.Where(o => o.Key != schema.Key).ToList();
        var fields = new List<FormulaFieldDto>();
        Add(fields, schema.Definition, string.Empty, 0, all, readable);
        if (schema.Definition.Properties.FirstOrDefault(p => p.Reference is { BelongsTo: true }) is { Reference: { } belongs } owner && Read(owner, readable))
        {
            fields.Add(new("owner", belongs.Target, FormulaFieldKind.Reference));
            if (all.FirstOrDefault(o => o.Key == belongs.Target) is { } parent)
            {
                Add(fields, parent.Definition, "owner.", 1, all, readable);
            }
        }

        foreach (var child in all.Where(o => o.Definition.Properties.Any(p => p.Reference is { BelongsTo: true } r && r.Target == schema.Key)).OrderBy(o => o.EntitySet, StringComparer.Ordinal))
        {
            fields.Add(new(child.EntitySet, child.Key, FormulaFieldKind.Collection));
            fields.AddRange(Values(child.Definition, readable).Select(p => new FormulaFieldDto($"{child.EntitySet}.{p.Name}", TypeOf(p.Type))));
        }

        return fields;
    }

    private static void Add(List<FormulaFieldDto> fields, DynamicSchemaDefinition definition, string prefix, int depth, List<DynamicFormulaSchema> all, Func<DynamicPropertyDefinition, bool>? readable)
    {
        foreach (var property in definition.Properties.Where(p => p.Type != DynamicPropertyType.Files && Read(p, readable)).OrderBy(p => p.Order).ThenBy(p => p.Name, StringComparer.Ordinal))
        {
            if (property is { Type: DynamicPropertyType.Reference, Reference: { } reference })
            {
                fields.Add(new(prefix + property.Name, reference.Target, FormulaFieldKind.Reference));
                if (depth < MostNavigations && all.FirstOrDefault(o => o.Key == reference.Target) is { } target)
                {
                    Add(fields, target.Definition, $"{prefix}{property.Name}.", depth + 1, all, readable);
                }
            }
            else
            {
                fields.Add(new(prefix + property.Name, TypeOf(property.Type)));
            }
        }
    }

    /// <summary>The type as people read it (English, the client translates), the same words as the schema editor.</summary>
    public static string TypeOf(DynamicPropertyType type) => type switch
    {
        DynamicPropertyType.LongText => "Multiline text",
        DynamicPropertyType.DateTime => "Date and time",
        DynamicPropertyType.Boolean => "Yes or no",
        DynamicPropertyType.ValueList => "Value list",
        DynamicPropertyType.Url => "Web address",
        DynamicPropertyType.TimeSeries => "Time series",
        _ => type.ToString(),
    };

    private static IEnumerable<DynamicPropertyDefinition> Values(DynamicSchemaDefinition definition, Func<DynamicPropertyDefinition, bool>? readable) =>
        definition.Properties.Where(p => p.Type is not (DynamicPropertyType.Files or DynamicPropertyType.Reference) && Read(p, readable)).OrderBy(p => p.Order);

    private static bool Read(DynamicPropertyDefinition property, Func<DynamicPropertyDefinition, bool>? readable) => readable?.Invoke(property) ?? true;
}
