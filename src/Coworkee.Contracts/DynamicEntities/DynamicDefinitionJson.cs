using System.Text.Json;
using System.Text.Json.Serialization;

namespace Coworkee.Contracts.DynamicEntities;

/// <summary>
/// The stored text of a definition: camel case, enums as names, nothing for null, members in a fixed order, texts per language ordered by language and
/// unknown members last in ordinal order, so equal definitions give equal text. A definition of a newer library is read with what this one does not
/// know kept, and never written.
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
    public static string Serialize(DynamicSchemaDefinition definition) =>
        definition.IsNewer ? throw new DynamicDefinitionNewerException(definition.Format) : JsonSerializer.Serialize(definition, Options);

    /// <summary>Reads a definition. One of a higher format comes back with <see cref="DynamicSchemaDefinition.IsNewer"/> when this library can read it.</summary>
    /// <exception cref="DynamicDefinitionNewerException">It uses a type, mode or style this library does not know.</exception>
    /// <exception cref="JsonException">It is no definition: a property without id, name or type, a null where a value belongs, a number for a name.</exception>
    public static DynamicSchemaDefinition Parse(string text)
    {
        var read = JsonSerializer.Deserialize<DynamicSchemaDefinition>(text, Options) ?? throw new JsonException("The definition is empty.");
        if (read.Format < 1 || HasNull(read.Groups) || HasNull(read.Properties) || read.Properties.Any(p => p.Choices is { } choices && HasNull(choices)))
        {
            throw new JsonException("The definition has a format below 1 or an empty element.");
        }

        return read;
    }

    private static bool HasNull<T>(IReadOnlyList<T> list)
        where T : class => list.Any(item => item is null);

    /// <summary>Keys are language codes and stay as written (no camel case); written in ordinal order.</summary>
    private sealed class OrderedTexts : JsonConverter<IReadOnlyDictionary<string, string>>
    {
        public override IReadOnlyDictionary<string, string> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            var texts = JsonSerializer.Deserialize<Dictionary<string, string>>(ref reader) ?? throw new JsonException("Texts per language are missing.");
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
/// A definition written by a newer library: a higher format, or a name of a type, mode or style this one does not know. Such a definition is not
/// saved, published, changed or exported here; the error code is <see cref="DynamicDefinitionJson.NewerCode"/>.
/// </summary>
public sealed class DynamicDefinitionNewerException : JsonException
{
    public DynamicDefinitionNewerException(int format)
        : base($"The definition has the format {format}; this version of the library writes format {DynamicDefinitionJson.CurrentFormat}. Update the library to change it.")
    {
    }

    public DynamicDefinitionNewerException(string enumName, string value)
        : base($"'{value}' is no {enumName} this version of the library knows. Update the library to change the definition.")
    {
    }

    public string Code => DynamicDefinitionJson.NewerCode;
}

/// <summary>
/// An enum as its name, also where the serializer's own options apply (request bodies). A number is refused; a name this library does not know is a
/// <see cref="DynamicDefinitionNewerException"/>.
/// </summary>
public sealed class DynamicEnumConverter<T> : JsonConverter<T>
    where T : struct, Enum
{
    private static readonly Dictionary<string, T> Values = Enum.GetValues<T>().ToDictionary(value => value.ToString(), StringComparer.Ordinal);

    public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType != JsonTokenType.String ? throw new JsonException($"A {typeof(T).Name} is written as its name.")
        : Values.TryGetValue(reader.GetString()!, out var value) ? value
        : throw new DynamicDefinitionNewerException(typeof(T).Name, reader.GetString()!);

    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
        writer.WriteStringValue(Enum.IsDefined(value) ? value.ToString() : throw new JsonException($"{value} is no {typeof(T).Name}."));
}
