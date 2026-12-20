using System.Text.Json;
using System.Text.Json.Serialization;

namespace Coworkee.Contracts.DynamicEntities;

/// <summary>
/// The stored text of a definition: camel case, enums as names, nothing for null, members in a fixed order, texts per language ordered by language and
/// unknown members last in ordinal order, so equal definitions give equal text. A definition of a newer library is read with what this one does not
/// know kept, and never written. Compare definitions by this text (<c>Serialize(Parse(x))</c> on both sides), never as records: their lists and
/// texts per language are compared by reference.
/// </summary>
public static class DynamicDefinitionJson
{
    /// <summary>The format this library writes.</summary>
    public const int CurrentFormat = 1;

    /// <summary>The error code of a definition this library must not write: <see cref="DynamicDefinitionNewerException"/>.</summary>
    public const string NewerCode = "dynamic.definition_newer";

    /// <summary>The same rules for the other stored JSON of a schema (titles, columns, tenants). A member without a default must be there, and null only where the type allows it.</summary>
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        Converters = { new OrderedTexts() },
    };

    /// <summary>The text to store or export.</summary>
    /// <exception cref="DynamicDefinitionNewerException">The definition has a format above <see cref="CurrentFormat"/>.</exception>
    /// <exception cref="JsonException">It cannot be written: a value outside its enum, or an <see cref="DynamicSchemaDefinition.Extra"/> key named like a member.</exception>
    public static string Serialize(DynamicSchemaDefinition definition) =>
        definition.IsNewer ? throw new DynamicDefinitionNewerException(definition.Format) : JsonSerializer.Serialize(Checked(definition), Options);

    /// <summary>Reads a definition. One of a higher format comes back with <see cref="DynamicSchemaDefinition.IsNewer"/> when this library can read it.</summary>
    /// <exception cref="DynamicDefinitionNewerException">It has a higher format and uses a type, mode or style this library does not know.</exception>
    /// <exception cref="JsonException">
    /// It is no definition: a property without id, name or type, a null where a value belongs, a number for a name, or, in a format this library
    /// writes, a name of a type, mode or style that does not exist (the message lists those that do).
    /// </exception>
    public static DynamicSchemaDefinition Parse(string text)
    {
        DynamicSchemaDefinition read;
        try
        {
            read = JsonSerializer.Deserialize<DynamicSchemaDefinition>(text, Options) ?? throw new JsonException("The definition is empty.");
        }
        catch (UnknownNameException unknown)
        {
            // a converter does not know the format of the text it is in: only here an unknown name becomes "written by a newer library"
            throw FormatOf(text) is > CurrentFormat and var format ? new DynamicDefinitionNewerException(format) : new JsonException(unknown.Message, unknown);
        }

        if (read.Format < 1 || HasNull(read.Groups) || HasNull(read.Properties) || read.Properties.Any(p => p.Choices is { } choices && HasNull(choices)))
        {
            throw new JsonException("The definition has a format below 1 or an empty element.");
        }

        return Checked(read);
    }

    /// <summary>The text of a schema's applied columns (<c>DynamicSchema.Columns</c>).</summary>
    /// <exception cref="JsonException">A column has an <see cref="DynamicColumn.Extra"/> key named like a member.</exception>
    public static string SerializeColumns(IReadOnlyList<DynamicColumn> columns) => JsonSerializer.Serialize(Checked(columns), Options);

    /// <summary>Reads a schema's applied columns, with what a newer library wrote kept.</summary>
    /// <exception cref="JsonException">
    /// It is no column list, also when a column has a type this library does not know: the list has no format of its own. Whether the schema is one of a
    /// newer library say its definitions (<see cref="Parse"/>); read them first.
    /// </exception>
    public static IReadOnlyList<DynamicColumn> ParseColumns(string text)
    {
        try
        {
            return JsonSerializer.Deserialize<IReadOnlyList<DynamicColumn>>(text, Options) is { } columns && !HasNull(columns)
                ? Checked(columns)
                : throw new JsonException("The column list is empty or has an empty element.");
        }
        catch (UnknownNameException unknown)
        {
            throw new JsonException(unknown.Message, unknown);
        }
    }

    private static DynamicSchemaDefinition Checked(DynamicSchemaDefinition definition)
    {
        CheckExtra(typeof(DynamicSchemaDefinition), definition.Extra);
        foreach (var group in definition.Groups)
        {
            CheckExtra(typeof(DynamicGroupDefinition), group.Extra);
        }

        foreach (var property in definition.Properties)
        {
            CheckExtra(typeof(DynamicPropertyDefinition), property.Extra);
            CheckExtra(typeof(DynamicReference), property.Reference?.Extra);
            CheckExtra(typeof(DynamicTimeSeries), property.TimeSeries?.Extra);
            CheckExtra(typeof(DynamicPropertyAi), property.Ai?.Extra);
            foreach (var choice in property.Choices ?? [])
            {
                CheckExtra(typeof(DynamicChoice), choice.Extra);
            }
        }

        return definition;
    }

    private static IReadOnlyList<DynamicColumn> Checked(IReadOnlyList<DynamicColumn> columns)
    {
        foreach (var column in columns)
        {
            CheckExtra(typeof(DynamicColumn), column.Extra);
        }

        return columns;
    }

    /// <summary>
    /// The members each record has, written out: the client is trimmed, so nothing here asks a type for its properties. A test compares the lists
    /// with the records.
    /// </summary>
    internal static IReadOnlyDictionary<Type, string[]> Known { get; } = new Dictionary<Type, string[]>
    {
        [typeof(DynamicSchemaDefinition)] =
            [nameof(DynamicSchemaDefinition.Format), nameof(DynamicSchemaDefinition.Groups), nameof(DynamicSchemaDefinition.Properties), nameof(DynamicSchemaDefinition.IsNewer), nameof(DynamicSchemaDefinition.Extra)],
        [typeof(DynamicGroupDefinition)] = [nameof(DynamicGroupDefinition.Name), nameof(DynamicGroupDefinition.Titles), nameof(DynamicGroupDefinition.Order), nameof(DynamicGroupDefinition.Extra)],
        [typeof(DynamicChoice)] = [nameof(DynamicChoice.Value), nameof(DynamicChoice.Titles), nameof(DynamicChoice.Extra)],
        [typeof(DynamicReference)] = [nameof(DynamicReference.Target), nameof(DynamicReference.BelongsTo), nameof(DynamicReference.Extra)],
        [typeof(DynamicTimeSeries)] = [nameof(DynamicTimeSeries.From), nameof(DynamicTimeSeries.To), nameof(DynamicTimeSeries.Aggregate), nameof(DynamicTimeSeries.Extra)],
        [typeof(DynamicPropertyAi)] =
            [nameof(DynamicPropertyAi.FromDocuments), nameof(DynamicPropertyAi.Description), nameof(DynamicPropertyAi.FormatHint), nameof(DynamicPropertyAi.Aliases), nameof(DynamicPropertyAi.Examples), nameof(DynamicPropertyAi.Extra)],
        [typeof(DynamicColumn)] =
        [
            nameof(DynamicColumn.Id), nameof(DynamicColumn.PropertyId), nameof(DynamicColumn.Name), nameof(DynamicColumn.Type), nameof(DynamicColumn.MaxLength), nameof(DynamicColumn.SinceVersion),
            nameof(DynamicColumn.Target), nameof(DynamicColumn.BelongsTo), nameof(DynamicColumn.Extra),
        ],
        [typeof(DynamicPropertyDefinition)] =
        [
            nameof(DynamicPropertyDefinition.Id), nameof(DynamicPropertyDefinition.Name), nameof(DynamicPropertyDefinition.Type), nameof(DynamicPropertyDefinition.Titles),
            nameof(DynamicPropertyDefinition.Descriptions), nameof(DynamicPropertyDefinition.Group), nameof(DynamicPropertyDefinition.Order), nameof(DynamicPropertyDefinition.Required),
            nameof(DynamicPropertyDefinition.Default), nameof(DynamicPropertyDefinition.Unique), nameof(DynamicPropertyDefinition.Min), nameof(DynamicPropertyDefinition.Max),
            nameof(DynamicPropertyDefinition.MaxLength), nameof(DynamicPropertyDefinition.Pattern), nameof(DynamicPropertyDefinition.ShowInList), nameof(DynamicPropertyDefinition.ShowInDialog),
            nameof(DynamicPropertyDefinition.Facet), nameof(DynamicPropertyDefinition.Searchable), nameof(DynamicPropertyDefinition.Indexed), nameof(DynamicPropertyDefinition.Sensitive),
            nameof(DynamicPropertyDefinition.ReadPermission), nameof(DynamicPropertyDefinition.WritePermission), nameof(DynamicPropertyDefinition.Choices), nameof(DynamicPropertyDefinition.Reference),
            nameof(DynamicPropertyDefinition.ColumnId), nameof(DynamicPropertyDefinition.Formula), nameof(DynamicPropertyDefinition.ValueList), nameof(DynamicPropertyDefinition.TimeSeries),
            nameof(DynamicPropertyDefinition.Ai), nameof(DynamicPropertyDefinition.Extra),
        ],
    };

    /// <summary>Extra is a dictionary anyone can fill: a key named like a member would be written twice, and the last one wins at the next read.</summary>
    private static void CheckExtra(Type record, DynamicExtraMembers? extra)
    {
        if (extra is not { Count: > 0 })
        {
            return;
        }

        if (extra.Keys.FirstOrDefault(key => Known[record].Contains(key, StringComparer.OrdinalIgnoreCase)) is { } taken)
        {
            throw new JsonException($"'{taken}' is a member of {record.Name} and cannot be among the members this library does not know.");
        }
    }

    private static int FormatOf(string text)
    {
        using var document = JsonDocument.Parse(text);
        return document.RootElement.ValueKind == JsonValueKind.Object
            && document.RootElement.EnumerateObject().LastOrDefault(member => string.Equals(member.Name, "format", StringComparison.OrdinalIgnoreCase)) is { Value.ValueKind: JsonValueKind.Number } member
            && member.Value.TryGetInt32(out var format) ? format : CurrentFormat;
    }

    private static bool HasNull<T>(IReadOnlyList<T> list)
        where T : class => list.Any(item => item is null);

    /// <summary>Keys are language codes and stay as written (no camel case); written in ordinal order.</summary>
    private sealed class OrderedTexts : JsonConverter<IReadOnlyDictionary<string, string>>
    {
        public override IReadOnlyDictionary<string, string> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            // never null: a converter is not asked for a null, the serializer refuses it for a member that is not nullable
            var texts = JsonSerializer.Deserialize<Dictionary<string, string>>(ref reader)!;
            return texts.Values.Any(text => text is null) ? throw new JsonException("A text per language is null.") : texts;
        }

        public override void Write(Utf8JsonWriter writer, IReadOnlyDictionary<string, string> value, JsonSerializerOptions options)
        {
            writer.WriteStartObject();
            foreach (var (key, text) in value.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                writer.WriteString(key, text);
            }

            writer.WriteEndObject();
        }
    }
}

/// <summary>
/// A definition written by a newer library: a higher format (which may use names of types, modes or styles this one does not know). Such a definition is
/// not saved, published, changed or exported here; the error code is <see cref="DynamicDefinitionJson.NewerCode"/>.
/// </summary>
public sealed class DynamicDefinitionNewerException(int format)
    : JsonException($"The definition has the format {format}; this version of the library writes format {DynamicDefinitionJson.CurrentFormat}. Update the library to change it.")
{
    public string Code => DynamicDefinitionJson.NewerCode;
}

/// <summary>A name no value of the enum has. <see cref="DynamicDefinitionJson.Parse"/> reads it as "newer" when the text has a higher format; everywhere else it is a mistake of the writer.</summary>
internal sealed class UnknownNameException(string message) : JsonException(message);

/// <summary>
/// An enum as its name, also where the serializer's own options apply (request bodies). A number is refused, and so is a name no value has: the message
/// lists the names there are.
/// </summary>
public sealed class DynamicEnumConverter<T> : JsonConverter<T>
    where T : struct, Enum
{
    private static readonly Dictionary<string, T> Values = Enum.GetValues<T>().ToDictionary(value => value.ToString(), StringComparer.Ordinal);

    public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType != JsonTokenType.String ? throw new JsonException($"A {typeof(T).Name} is written as its name.")
        : Values.TryGetValue(reader.GetString()!, out var value) ? value
        : throw new UnknownNameException($"'{reader.GetString()}' is no {typeof(T).Name}. Allowed: {string.Join(", ", Values.Keys)}.");

    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
        writer.WriteStringValue(Enum.IsDefined(value) ? value.ToString() : throw new JsonException($"{value} is no {typeof(T).Name}."));
}
