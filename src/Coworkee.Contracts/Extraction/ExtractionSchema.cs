using System.Collections;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Coworkee.Contracts.Data;

namespace Coworkee.Contracts.Extraction;

/// <summary>
/// What to extract from a document: a list of fields, stored as JSON (a later dynamic entity keeps its schema like this). Build it from a .NET type with
/// <see cref="For{T}"/>, from an import target (<c>ExtractionSchema.Of(import, registry)</c> in Coworkee.Extraction), let the AI propose the fields with
/// <see cref="Auto"/>, or write the fields by hand.
/// </summary>
public sealed partial record ExtractionSchema
{
    /// <summary>The key extractions are stored under next to the document; <see cref="EffectiveKey"/> hashes the fields when it is empty.</summary>
    public string? Key { get; init; }

    /// <summary>What the document is, e.g. "Invoice"; told to the AI.</summary>
    public string? Title { get; init; }

    /// <summary>Extra instructions for the AI, e.g. "amounts are net" or, with <see cref="Auto"/>, what to look for.</summary>
    public string? Instructions { get; init; }

    /// <summary>The AI proposes the fields itself; the result carries them as its schema.</summary>
    [JsonPropertyName("auto")]
    public bool IsAuto { get; init; }

    public IReadOnlyList<ExtractionField> Fields { get; init; } = [];

    /// <summary><see cref="Key"/>, else <c>schema-</c> and a hash of the fields, so the same fields find the same stored extraction.</summary>
    [JsonIgnore]
    public string EffectiveKey => Key is { Length: > 0 } key ? key : "schema-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(this with { Key = null }, Json))))[..16];

    /// <summary>The AI proposes the fields (names, labels, types) and extracts them; <paramref name="hint"/> says what to look for.</summary>
    public static ExtractionSchema Auto(string? hint = null) => new() { Key = "auto", IsAuto = true, Instructions = hint };

    /// <summary>
    /// The public properties of <typeparamref name="T"/>: <c>[Display]</c>/<c>[DisplayName]</c> for the label, <c>[Description]</c>, <c>[Required]</c>
    /// (or <c>required</c>), <c>[AllowedValues]</c>, <c>[ExtractionHint]</c> for aliases, examples and format; enums take their member names, collections of
    /// classes become line items. Names are camel case (or <c>[JsonPropertyName]</c>), so <see cref="DocumentExtraction.ValuesAs{T}"/> reads them back.
    /// </summary>
    public static ExtractionSchema For<T>(string? key = null) =>
        new() { Key = key, Title = Label(typeof(T).GetCustomAttribute<DisplayAttribute>()?.GetName(), typeof(T).Name), Fields = FieldsOf(typeof(T), 0) };

    /// <summary>The fields as the JSON schema of the extracted object: every field listed and nullable, no other properties (strict structured output).</summary>
    public JsonElement ToJsonSchema() => JsonSerializer.SerializeToElement(ObjectSchema(Fields));

    /// <summary>The first problem of the fields (empty, a name that is no identifier or given twice, a list without fields); null when they are fine.</summary>
    public string? Problem()
    {
        if (!IsAuto && Fields.Count == 0)
        {
            return "The schema has no fields.";
        }

        return Check(Fields, 0);

        static string? Check(IReadOnlyList<ExtractionField> fields, int depth)
        {
            if (fields.GroupBy(f => f.Name, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } twice)
            {
                return $"The field '{twice.Key}' is given twice.";
            }

            foreach (var field in fields)
            {
                if (!Identifier().IsMatch(field.Name ?? string.Empty))
                {
                    return $"'{field.Name}' is no field name: letters, digits and underscores, starting with a letter.";
                }

                if (field.Type == ExtractionFieldType.Items && (field.Fields is not { Count: > 0 } || depth > 0))
                {
                    return depth > 0 ? $"'{field.Name}': line items cannot hold line items." : $"'{field.Name}' lists entries without fields.";
                }

                if (field.Type == ExtractionFieldType.Enum && field.AllowedValues is not { Count: > 0 })
                {
                    return $"'{field.Name}' names no allowed values.";
                }

                if (field.References is { } references && (references.Count > ExtractionField.MaxReferences || references.Any(r => r.Region is { IsValid: false })))
                {
                    return $"'{field.Name}' has more than {ExtractionField.MaxReferences} reference pictures, or a region outside its picture.";
                }

                if (field.Fields is { Count: > 0 } nested && Check(nested, depth + 1) is { } problem)
                {
                    return problem;
                }
            }

            return null;
        }
    }

    /// <summary>The most allowed values put into the JSON schema as <c>enum</c>; more stay in the description only.</summary>
    public const int MaxEnumValues = 200;

    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private static JsonObject ObjectSchema(IEnumerable<ExtractionField> fields)
    {
        var list = fields.ToList();
        var properties = new JsonObject();
        foreach (var field in list)
        {
            properties[field.Name] = FieldSchema(field);
        }

        return new JsonObject
        {
            ["type"] = "object",
            ["properties"] = properties,
            ["required"] = new JsonArray([.. list.Select(f => (JsonNode)f.Name)]),
            ["additionalProperties"] = false,
        };
    }

    private static JsonObject FieldSchema(ExtractionField field)
    {
        if (field.Type == ExtractionFieldType.Items)
        {
            return new JsonObject { ["type"] = "array", ["description"] = Describe(field), ["items"] = ObjectSchema(field.Fields ?? []) };
        }

        var type = field.Type switch
        {
            ExtractionFieldType.Number or ExtractionFieldType.Money => "number",
            ExtractionFieldType.Boolean => "boolean",
            _ => "string",
        };
        var schema = new JsonObject { ["type"] = new JsonArray(type, "null"), ["description"] = Describe(field) };
        if (field.AllowedValues is { Count: > 0 and <= MaxEnumValues } allowed && type == "string" && !field.OpenValues)
        {
            schema["enum"] = new JsonArray([.. allowed.Select(v => (JsonNode?)v), null]);
        }

        return schema;
    }

    /// <summary>Label, description, format, aliases, examples and allowed values in one text, for the JSON schema and the prompt.</summary>
    public static string Describe(ExtractionField field)
    {
        var parts = new List<string> { field.Label };
        if (field.Description is { Length: > 0 } description)
        {
            parts.Add(description);
        }

        parts.Add(field.Type switch
        {
            ExtractionFieldType.Date => "Date as yyyy-MM-dd.",
            ExtractionFieldType.DateTime => "Date and time as ISO 8601 (yyyy-MM-ddTHH:mm:ss, with offset when the document names one).",
            ExtractionFieldType.Money => "Amount as a plain number with a dot for decimals, without currency.",
            ExtractionFieldType.Number => "Plain number with a dot for decimals.",
            ExtractionFieldType.Items => "One entry per line item, in the order of the document.",
            _ => string.Empty,
        });
        if (field.FormatHint is { Length: > 0 } format)
        {
            parts.Add($"Format: {format}.");
        }

        if (field.Aliases is { Count: > 0 } aliases)
        {
            parts.Add($"Also called: {string.Join(", ", aliases)}.");
        }

        if (field.Examples is { Count: > 0 } examples)
        {
            parts.Add($"Examples: {string.Join(", ", examples)}.");
        }

        if (field.AllowedValues is { Count: > MaxEnumValues } many)
        {
            parts.Add(field.OpenValues ? $"Known values: {string.Join(", ", many.Take(500))}." : $"One of: {string.Join(", ", many.Take(500))}.");
        }

        if (field.Required)
        {
            parts.Add("Required.");
        }

        return string.Join(" ", parts.Where(p => p.Length > 0));
    }

    private static List<ExtractionField> FieldsOf(Type type, int depth) =>
    [
        .. type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.CanRead && p.GetIndexParameters().Length == 0 && p.GetCustomAttribute<JsonIgnoreAttribute>() is null)
            .Select(p => FieldOf(p, depth))
            .OfType<ExtractionField>(),
    ];

    private static ExtractionField? FieldOf(PropertyInfo property, int depth)
    {
        var display = property.GetCustomAttribute<DisplayAttribute>();
        var hint = property.GetCustomAttribute<ExtractionHintAttribute>();
        var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
        var item = Item(type);
        var (kind, allowed) = item is not null ? (ExtractionFieldType.Items, (IReadOnlyList<string>?)null) : Kind(type, property);
        if (kind is null || (item is not null && depth > 0))
        {
            return null;
        }

        return new ExtractionField
        {
            Name = property.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name ?? JsonNamingPolicy.CamelCase.ConvertName(property.Name),
            Label = Label(display?.GetName() ?? property.GetCustomAttribute<DisplayNameAttribute>()?.DisplayName, property.Name),
            Type = kind.Value,
            Description = property.GetCustomAttribute<DescriptionAttribute>()?.Description ?? display?.GetDescription(),
            Required = property.GetCustomAttribute<RequiredAttribute>() is not null || property.GetCustomAttribute<System.Runtime.CompilerServices.RequiredMemberAttribute>() is not null,
            AllowedValues = allowed ?? property.GetCustomAttribute<AllowedValuesAttribute>()?.Values.Select(v => v?.ToString()).OfType<string>().ToList(),
            Aliases = hint?.Aliases is { Length: > 0 } aliases ? aliases : null,
            Examples = hint?.Examples is { Length: > 0 } examples ? examples : null,
            FormatHint = hint?.Format,
            Fields = item is not null ? FieldsOf(item, depth + 1) : null,
        };
    }

    private static (ExtractionFieldType?, IReadOnlyList<string>?) Kind(Type type, PropertyInfo property)
    {
        var dataType = property.GetCustomAttribute<DataTypeAttribute>()?.DataType;
        return type switch
        {
            _ when type.IsEnum => (ExtractionFieldType.Enum, Enum.GetNames(type)),
            _ when type == typeof(string) || type == typeof(Guid) => (ExtractionFieldType.Text, null),
            _ when type == typeof(bool) => (ExtractionFieldType.Boolean, null),
            _ when type == typeof(decimal) && dataType == DataType.Currency => (ExtractionFieldType.Money, null),
            _ when type == typeof(DateOnly) || (type == typeof(DateTime) && dataType == DataType.Date) => (ExtractionFieldType.Date, null),
            _ when type == typeof(DateTime) || type == typeof(DateTimeOffset) => (ExtractionFieldType.DateTime, null),
            _ when type.IsPrimitive || type == typeof(decimal) => (ExtractionFieldType.Number, null),
            _ => (null, null),
        };
    }

    // a collection of classes (not string): its entries are line items
    private static Type? Item(Type type)
    {
        if (type == typeof(string) || !typeof(IEnumerable).IsAssignableFrom(type))
        {
            return null;
        }

        var item = type.IsArray ? type.GetElementType() : type.GetInterfaces().Append(type)
            .FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>))?.GetGenericArguments()[0];
        return item is { IsClass: true } && item != typeof(string) ? item : null;
    }

    private static string Label(string? label, string name) => label is { Length: > 0 } ? label : EnumLabels.Humanize(name);

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_]{0,63}$")]
    private static partial Regex Identifier();
}
