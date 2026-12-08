using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Coworkee.Contracts.Extraction;

/// <summary>
/// The data extracted from one document with one schema: the values (a JSON object in the shape of <see cref="Schema"/>), evidence per field, the text the
/// AI read, the corrections of the person who reviewed it. Stored ones carry their source and <see cref="Id"/>; a direct extraction in code has neither.
/// </summary>
public sealed record DocumentExtraction
{
    public Guid? Id { get; init; }

    public string? SourceKind { get; init; }

    public string? SourceId { get; init; }

    public required string SchemaKey { get; init; }

    /// <summary>The schema extracted with; for <see cref="ExtractionSchema.Auto"/> the fields the AI proposed.</summary>
    public required ExtractionSchema Schema { get; init; }

    public ExtractionStatus Status { get; init; }

    /// <summary>What the AI found; null until it is done.</summary>
    public JsonElement? Values { get; init; }

    public IReadOnlyList<ExtractionEvidence> Evidence { get; init; } = [];

    /// <summary>The text of the document page by page, joined with form feeds; left out of lists and of the panel's reads.</summary>
    public string? Text { get; init; }

    public string? FileName { get; init; }

    /// <summary>Who read the text: <c>tika</c>, <c>text</c> (a plain text file) or <c>none</c> (the AI read the file itself).</summary>
    public string? Engine { get; init; }

    /// <summary>The AI model that extracted the values.</summary>
    public string? Model { get; init; }

    /// <summary>Parts that went wrong without failing the whole: pages that could not be read, required values not found.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>Why it failed (<see cref="ExtractionStatus.Failed"/>).</summary>
    public string? Error { get; init; }

    /// <summary>The values as the reviewer corrected them; null until someone saved corrections.</summary>
    public JsonElement? Corrected { get; init; }

    public Guid? ReviewedBy { get; init; }

    public DateTimeOffset? ReviewedAt { get; init; }

    public DateTimeOffset? StartedAt { get; init; }

    public DateTimeOffset? FinishedAt { get; init; }

    /// <summary>The corrected values when there are any, else the extracted ones.</summary>
    [JsonIgnore]
    public JsonElement? Current => Corrected ?? Values;

    /// <summary>
    /// <see cref="Current"/> read as <typeparamref name="T"/> (web defaults: camel case, enums by name), e.g. the type of <see cref="ExtractionSchema.For{T}"/>.
    /// A value the document did not have (null) leaves the property at its default, also for a property that is not nullable or <c>required</c>.
    /// </summary>
    public T? ValuesAs<T>() => Current is { ValueKind: JsonValueKind.Object } values ? WithoutNulls(JsonNode.Parse(values.GetRawText())).Deserialize<T>(Lenient) : default;

    private static readonly JsonSerializerOptions Lenient = new(ExtractionSchema.Json)
    {
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { info => { foreach (var property in info.Properties) { property.IsRequired = false; } } } },
    };

    private static JsonNode? WithoutNulls(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject value:
                foreach (var (name, child) in value.ToList())
                {
                    if (child is null)
                    {
                        value.Remove(name);
                    }
                    else
                    {
                        WithoutNulls(child);
                    }
                }

                break;
            case JsonArray items:
                foreach (var item in items)
                {
                    WithoutNulls(item);
                }

                break;
        }

        return node;
    }

    /// <summary>The evidence of one field path (<c>total</c>, <c>lines[0].amount</c>); null when the AI gave none.</summary>
    public ExtractionEvidence? EvidenceOf(string field) => Evidence.FirstOrDefault(e => string.Equals(e.Field, field, StringComparison.OrdinalIgnoreCase));
}
