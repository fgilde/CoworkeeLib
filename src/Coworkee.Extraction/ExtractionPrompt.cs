using System.Text;
using System.Text.Json.Nodes;
using Coworkee.Contracts.Extraction;

namespace Coworkee.Extraction;

/// <summary>The texts and JSON schemas the AI gets: the instructions with every field's hints, the pages of one part, the answer's envelope.</summary>
internal static class ExtractionPrompt
{
    public const int QuoteLength = 120;

    public static string Instructions(ExtractionSchema schema, ExtractionOptions? options, bool parts)
    {
        var text = new StringBuilder();
        text.AppendLine("You extract data from a document into JSON that matches the given schema.");
        text.AppendLine("- Take every value from the document only; never invent or guess one. A value the document does not contain is null.");
        text.AppendLine("- Dates as yyyy-MM-dd, date and time as ISO 8601, numbers with a dot for decimals and without thousands separators, units or currency symbols.");
        text.AppendLine("- A field with allowed values takes exactly one of them, or null. A field with known values takes the one the document means, else the value as the document writes it.");
        text.AppendLine("- Line items: one entry per item in the order of the document; never split one item into two entries and never join two items into one.");
        text.AppendLine($"- For every value you fill, add one evidence entry: field is its path (the field name, or list[index].name for a value of an entry, the index counted from 0), confidence how sure you are from 0 to 1, page the number of the \"--- Page n ---\" marker above it (null without markers), quote the passage of the document it comes from (at most {QuoteLength} characters, as written there).");
        text.AppendLine(parts
            ? "- The document comes in parts; you see one. Set continuesPrevious to true only when the first entry of a list on these pages continues the last entry of the previous pages (shown in the input): then repeat that entry with all its values as your first entry."
            : "- Set continuesPrevious to false.");
        if (schema.Title is { Length: > 0 } title)
        {
            text.AppendLine().AppendLine($"The document is: {title}.");
        }

        foreach (var instructions in new[] { schema.Instructions, options?.Instructions })
        {
            if (instructions is { Length: > 0 })
            {
                text.AppendLine().AppendLine(instructions);
            }
        }

        text.AppendLine().AppendLine("The fields:");
        AppendFields(text, schema.Fields, "- ");
        return text.ToString();
    }

    public static string Input(DocumentContent content, ExtractionChunk chunk, int parts, JsonObject? previous)
    {
        var text = new StringBuilder($"File: {content.FileName}\n");
        if (parts > 1)
        {
            text.AppendLine($"Part {chunk.Index + 1} of {parts}: pages {chunk.FirstPage} to {chunk.LastPage}.");
        }

        if (previous is { Count: > 0 })
        {
            text.AppendLine($"The previous pages ended with these entries: {previous.ToJsonString()}");
        }

        text.AppendLine();
        text.Append(chunk.Text.Length > 0 ? chunk.Text : "The text of the document could not be read; read the attached file.");
        return text.ToString();
    }

    /// <summary>The answer of one part: the values, the evidence and whether its first entries continue those of the part before.</summary>
    public static JsonObject Envelope(ExtractionSchema schema) => Strict(new JsonObject
    {
        ["values"] = JsonNode.Parse(schema.ToJsonSchema().GetRawText()),
        ["evidence"] = new JsonObject
        {
            ["type"] = "array",
            ["items"] = Strict(new JsonObject
            {
                ["field"] = new JsonObject { ["type"] = "string" },
                ["confidence"] = new JsonObject { ["type"] = "number" },
                ["page"] = new JsonObject { ["type"] = new JsonArray("integer", "null") },
                ["quote"] = new JsonObject { ["type"] = new JsonArray("string", "null") },
            }),
        },
        ["continuesPrevious"] = new JsonObject { ["type"] = "boolean" },
    });

    public const string ProposeInstructions = """
        You read a document and propose the fields a person would want to extract from it into a record: what identifies it, the parties, dates, amounts,
        references and its line items. Name each field in camelCase English (letters and digits only), give it a short label in the language of the
        document, its type and a description of where it is found. Use Items with fields for repeating lines (at most one level). Take at most 30 fields.
        The title says what kind of document it is.
        """;

    /// <summary>The answer of <see cref="ExtractionSchema.Auto"/>'s first step: the kind of document and its fields.</summary>
    public static JsonObject ProposalSchema()
    {
        JsonObject Field(bool nested)
        {
            var properties = new JsonObject
            {
                ["name"] = new JsonObject { ["type"] = "string" },
                ["label"] = new JsonObject { ["type"] = "string" },
                ["type"] = new JsonObject
                {
                    ["type"] = "string",
                    ["enum"] = new JsonArray([.. Enum.GetNames<ExtractionFieldType>().Where(t => t != nameof(ExtractionFieldType.Enum) && (nested || t != nameof(ExtractionFieldType.Items))).Select(t => (JsonNode)t)]),
                },
                ["description"] = new JsonObject { ["type"] = new JsonArray("string", "null") },
            };
            if (nested)
            {
                properties["fields"] = new JsonObject { ["type"] = new JsonArray("array", "null"), ["items"] = Field(nested: false) };
            }

            return Strict(properties);
        }

        return Strict(new JsonObject
        {
            ["title"] = new JsonObject { ["type"] = "string" },
            ["fields"] = new JsonObject { ["type"] = "array", ["items"] = Field(nested: true) },
        });
    }

    private static JsonObject Strict(JsonObject properties) => new()
    {
        ["type"] = "object",
        ["properties"] = properties,
        ["required"] = new JsonArray([.. properties.Select(p => (JsonNode)p.Key)]),
        ["additionalProperties"] = false,
    };

    private static void AppendFields(StringBuilder text, IEnumerable<ExtractionField> fields, string indent)
    {
        foreach (var field in fields)
        {
            text.AppendLine($"{indent}{field.Name} ({field.Type}): {ExtractionSchema.Describe(field)}");
            if (field.AllowedValues is { Count: > 0 and <= ExtractionSchema.MaxEnumValues } allowed)
            {
                text.AppendLine($"{indent}  {(field.OpenValues ? "Known values" : "Allowed values")}: {string.Join(", ", allowed)}");
            }

            if (field.Fields is { Count: > 0 } nested)
            {
                AppendFields(text, nested, "  " + indent);
            }
        }
    }
}

/// <summary>Consecutive pages of a document, sent to the AI together; pages 0 to 0 when the document has no text.</summary>
internal sealed record ExtractionChunk(int Index, int FirstPage, int LastPage, string Text)
{
    public string Pages => FirstPage == LastPage ? FirstPage.ToString(System.Globalization.CultureInfo.InvariantCulture) : $"{FirstPage}-{LastPage}";

    public static List<ExtractionChunk> Of(IReadOnlyList<string> pages, int pagesPerChunk, int maxCharacters)
    {
        var chunks = new List<ExtractionChunk>();
        var text = new StringBuilder();
        var first = 1;
        for (var i = 0; i < pages.Count; i++)
        {
            var page = $"--- Page {i + 1} ---\n{pages[i].Trim()}\n\n";
            if (i + 1 > first && (i + 1 - first >= pagesPerChunk || text.Length + page.Length > maxCharacters))
            {
                chunks.Add(new ExtractionChunk(chunks.Count, first, i, text.ToString().TrimEnd()));
                text.Clear();
                first = i + 1;
            }

            text.Append(page);
        }

        if (pages.Count > 0)
        {
            chunks.Add(new ExtractionChunk(chunks.Count, first, pages.Count, text.ToString().TrimEnd()));
        }

        return chunks;
    }
}
