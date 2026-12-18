using System.Text.Json;
using System.Text.Json.Serialization;

namespace Coworkee.Contracts.DynamicEntities;

/// <summary>
/// The stored text of a definition: camel case, enums as names, nothing for null, members in a fixed order and texts per language ordered by language,
/// so equal definitions give equal text. Members the library does not know are left out when it reads.
/// </summary>
public static class DynamicDefinitionJson
{
    /// <summary>The same rules for the other stored JSON of a schema (titles, columns, tenants).</summary>
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(), new OrderedTexts() },
    };

    public static string Serialize(DynamicSchemaDefinition definition) => JsonSerializer.Serialize(definition, Options);

    public static DynamicSchemaDefinition Parse(string text) =>
        JsonSerializer.Deserialize<DynamicSchemaDefinition>(text, Options) is { } read
            ? new(read.Groups ?? [], read.Properties ?? [])
            : throw new JsonException("The definition is empty.");

    /// <summary>Keys are language codes and stay as written (no camel case); written in ordinal order.</summary>
    private sealed class OrderedTexts : JsonConverter<IReadOnlyDictionary<string, string>>
    {
        public override IReadOnlyDictionary<string, string> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            JsonSerializer.Deserialize<Dictionary<string, string>>(ref reader) ?? [];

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
