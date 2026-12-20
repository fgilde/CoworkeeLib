using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Coworkee.Application.Ai;
using Coworkee.Contracts.Extraction;
using Coworkee.Core.Results;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.Extraction;

/// <summary>
/// One structured-output request per part of the document (<see cref="DocumentExtractionOptions.PagesPerChunk"/>), merged into one record: a value
/// from the part that is surest of it, line items joined in order, an entry the next part continues joined into one. A failed part is a warning; only
/// when every part fails the extraction fails.
/// </summary>
internal sealed partial class DocumentDataExtractor(IServiceProvider services, IOptions<DocumentExtractionOptions> options) : IDocumentDataExtractor
{
    private static readonly Error Unavailable = Error.Forbidden("extraction.ai_unavailable", "No AI model is configured; an administrator sets one up under AI settings.");

    private IAiStructuredGenerator? Ai => services.GetService<IAiStructuredGenerator>();

    public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken) => Ai is { } ai && await ai.IsAvailableAsync(cancellationToken);

    public async Task<Result<DocumentExtraction>> ExtractAsync(
        DocumentContent content, DocumentText text, ExtractionSchema schema, ExtractionOptions? extraction, CancellationToken cancellationToken)
    {
        if (Ai is not { } ai || !await ai.IsAvailableAsync(cancellationToken))
        {
            return Unavailable;
        }

        var limits = options.Value;
        var warnings = new List<string>();
        if (text.Problem is { } problem)
        {
            warnings.Add(problem);
        }

        var pages = text.IsEmpty ? [] : text.Pages;
        if (pages.Count > limits.MaxPages)
        {
            warnings.Add($"Only the first {limits.MaxPages} of {pages.Count} pages were read.");
            pages = [.. pages.Take(limits.MaxPages)];
        }

        var chunks = ExtractionChunk.Of(pages, Math.Max(1, limits.PagesPerChunk), Math.Max(1000, limits.MaxChunkCharacters));
        var reads = await ai.ReadsAsync(content.ContentType, cancellationToken) && content.Bytes.Length <= AiChatFile.MaxBytes;
        var mode = extraction?.File ?? ExtractionFileMode.Auto;
        if (chunks.Count == 0)
        {
            if (!reads || mode == ExtractionFileMode.Never)
            {
                return Error.Validation("document", "The document has no text that could be read, and the AI model cannot read this kind of file. Scans and pictures need the text extraction server (OCR).");
            }

            chunks.Add(new ExtractionChunk(0, 0, 0, string.Empty));
        }

        var sendFile = reads && mode != ExtractionFileMode.Never && (mode == ExtractionFileMode.Always || chunks.Count == 1);
        IReadOnlyList<AiChatFile>? files = sendFile ? [new AiChatFile(content.FileName, content.ContentType, content.Bytes)] : null;
        string? model = null;
        if (schema.IsAuto)
        {
            var proposed = await ProposeAsync(ai, schema, ExtractionPrompt.Input(content, chunks[0], 1, null), files, cancellationToken);
            if (!proposed.IsSuccess)
            {
                return proposed.Error!;
            }

            schema = proposed.Value;
        }

        // the reference pictures first, each with its label, then the document
        var references = await ExtractionReferences.CollectAsync(services, ai, schema, cancellationToken);
        if (references.Count > 0)
        {
            files = [.. references, .. (files ?? []).Select(f => f with { Label = ExtractionReferences.DocumentLabel })];
        }

        var instructions = ExtractionPrompt.Instructions(schema, extraction, chunks.Count > 1);
        var envelope = JsonSerializer.SerializeToElement(ExtractionPrompt.Envelope(schema));
        var parts = new List<Part>();
        foreach (var chunk in chunks)
        {
            var input = ExtractionPrompt.Input(content, chunk, chunks.Count, parts.Count > 0 ? LastEntries(schema, parts[^1].Values) : null);
            var answer = await ai.GenerateAsync(new AiStructuredRequest(instructions, input, envelope, "document_extraction", files), cancellationToken);
            if (!answer.IsSuccess || Read(answer.Value.Value) is not { } part)
            {
                warnings.Add(chunks.Count > 1
                    ? $"Pages {chunk.Pages} could not be extracted: {answer.Error?.Message ?? "the answer did not match the schema."}"
                    : $"The document could not be extracted: {answer.Error?.Message ?? "the answer did not match the schema."}");
                continue;
            }

            model ??= answer.Value.Model;
            parts.Add(part);
        }

        if (parts.Count == 0)
        {
            return Error.Unexpected("extraction.failed", warnings[^1]);
        }

        var (values, evidence) = Merge(schema, parts);
        warnings.AddRange(schema.Fields.Where(f => f.Required && values[f.Name] is null or JsonArray { Count: 0 }).Select(f => $"{f.Label} was not found in the document."));
        return new DocumentExtraction
        {
            SchemaKey = schema.EffectiveKey,
            Schema = schema,
            Status = ExtractionStatus.Done,
            Values = JsonSerializer.SerializeToElement(values),
            Evidence = evidence,
            Text = text.IsEmpty ? null : text.Full,
            FileName = content.FileName,
            Engine = text.Engine,
            Model = model,
            Warnings = warnings,
        };
    }

    private sealed record Part(JsonObject Values, IReadOnlyList<ExtractionEvidence> Evidence, bool Continues);

    private static Part? Read(JsonElement answer)
    {
        if (JsonNode.Parse(answer.GetRawText()) is not JsonObject root || root["values"] is not JsonObject values)
        {
            return null;
        }

        var evidence = new List<ExtractionEvidence>();
        foreach (var item in root["evidence"] as JsonArray ?? [])
        {
            if (item is JsonObject entry && entry["field"]?.GetValueKind() == JsonValueKind.String)
            {
                var confidence = entry["confidence"]?.GetValueKind() == JsonValueKind.Number ? Math.Clamp(entry["confidence"]!.GetValue<double>(), 0, 1) : (double?)null;
                var page = entry["page"]?.GetValueKind() == JsonValueKind.Number ? (int)entry["page"]!.GetValue<double>() : (int?)null;
                var quote = entry["quote"]?.GetValueKind() == JsonValueKind.String ? entry["quote"]!.GetValue<string>() : null;
                evidence.Add(new ExtractionEvidence(entry["field"]!.GetValue<string>().Trim(), confidence, page > 0 ? page : null,
                    quote is { Length: > ExtractionPrompt.QuoteLength * 2 } ? quote[..(ExtractionPrompt.QuoteLength * 2)] + "…" : quote));
            }
        }

        var continues = root["continuesPrevious"]?.GetValueKind() == JsonValueKind.True;
        return new Part((JsonObject)values.DeepClone(), evidence, continues);
    }

    // the last entry of every list, for the next part to continue
    private static JsonObject LastEntries(ExtractionSchema schema, JsonObject values)
    {
        var last = new JsonObject();
        foreach (var field in schema.Fields.Where(f => f.Type == ExtractionFieldType.Items))
        {
            if (values[field.Name] is JsonArray { Count: > 0 } entries)
            {
                last[field.Name] = entries[^1]!.DeepClone();
            }
        }

        return last;
    }

    private static (JsonObject Values, List<ExtractionEvidence> Evidence) Merge(ExtractionSchema schema, List<Part> parts)
    {
        var values = new JsonObject();
        var evidence = new List<ExtractionEvidence>();
        foreach (var field in schema.Fields)
        {
            if (field.Type == ExtractionFieldType.Items)
            {
                var list = new JsonArray();
                foreach (var part in parts)
                {
                    var entries = part.Values[field.Name] as JsonArray ?? [];
                    var joined = part.Continues && list.Count > 0 && entries.Count > 0 && Continues(list[^1], entries[0]);
                    var offset = joined ? list.Count - 1 : list.Count;
                    if (joined)
                    {
                        Fill((JsonObject)list[^1]!, (JsonObject)entries[0]!);
                    }

                    foreach (var entry in entries.Skip(joined ? 1 : 0))
                    {
                        list.Add(Entry(field, entry));
                    }

                    foreach (var item in part.Evidence)
                    {
                        if (Path().Match(item.Field) is { Success: true } path && path.Groups[2].Success && Same(path.Groups[1].Value, field.Name)
                            && field.Fields!.FirstOrDefault(f => Same(f.Name, path.Groups[3].Value)) is { } inner)
                        {
                            var index = int.Parse(path.Groups[2].Value, CultureInfo.InvariantCulture) + offset;
                            if (index < list.Count && !evidence.Any(e => Same(e.Field, $"{field.Name}[{index}].{inner.Name}")))
                            {
                                evidence.Add(item with { Field = $"{field.Name}[{index}].{inner.Name}" });
                            }
                        }
                    }
                }

                values[field.Name] = list;
                continue;
            }

            // the value of the part that is surest of it; the first such part when they are equally sure
            var best = parts.Select(p => (Value: p.Values[field.Name], Evidence: p.Evidence.FirstOrDefault(e => Same(e.Field, field.Name))))
                .Where(p => IsValue(p.Value))
                .Select((p, i) => (p.Value, p.Evidence, Order: i))
                .OrderByDescending(p => p.Evidence?.Confidence ?? 0.5).ThenBy(p => p.Order)
                .FirstOrDefault();
            values[field.Name] = best.Value?.DeepClone();
            if (best.Value is not null)
            {
                evidence.Add((best.Evidence ?? new ExtractionEvidence(field.Name)) with { Field = field.Name });
            }
        }

        return (values, evidence);
    }

    // an entry with every field of the schema (null where the answer left one out)
    private static JsonObject Entry(ExtractionField field, JsonNode? entry)
    {
        var source = entry as JsonObject;
        var result = new JsonObject();
        foreach (var inner in field.Fields ?? [])
        {
            result[inner.Name] = source?[inner.Name]?.DeepClone();
        }

        return result;
    }

    // the next part's first entry continues the last one when no value of both differs
    private static bool Continues(JsonNode? last, JsonNode? first) =>
        last is JsonObject a && first is JsonObject b
        && b.All(p => !IsValue(p.Value) || !IsValue(a[p.Key]) || JsonNode.DeepEquals(a[p.Key], p.Value));

    private static void Fill(JsonObject last, JsonObject first)
    {
        foreach (var (key, value) in first.ToList())
        {
            if (IsValue(value) && !IsValue(last[key]))
            {
                last[key] = value!.DeepClone();
            }
        }
    }

    private static bool IsValue(JsonNode? node) => node is not null && node.GetValueKind() != JsonValueKind.Null;

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private async Task<Result<ExtractionSchema>> ProposeAsync(IAiStructuredGenerator ai, ExtractionSchema schema, string input, IReadOnlyList<AiChatFile>? files, CancellationToken cancellationToken)
    {
        var instructions = schema.Instructions is { Length: > 0 } hint ? $"{ExtractionPrompt.ProposeInstructions}\n{hint}" : ExtractionPrompt.ProposeInstructions;
        var answer = await ai.GenerateAsync(
            new AiStructuredRequest(instructions, input, JsonSerializer.SerializeToElement(ExtractionPrompt.ProposalSchema()), "document_fields", files), cancellationToken);
        if (!answer.IsSuccess)
        {
            return Error.Unexpected("extraction.failed", $"The AI could not propose fields: {answer.Error!.Message}");
        }

        var proposal = answer.Value.Value;
        var proposed = schema with
        {
            IsAuto = false,
            Title = proposal.TryGetProperty("title", out var title) && title.ValueKind == JsonValueKind.String ? title.GetString() : null,
            Fields = Fields(proposal, depth: 0),
        };
        return proposed.Problem() is { } problem ? Error.Unexpected("extraction.failed", $"The AI proposed unusable fields: {problem}") : proposed;
    }

    private static List<ExtractionField> Fields(JsonElement owner, int depth)
    {
        var fields = new List<ExtractionField>();
        if (!owner.TryGetProperty("fields", out var list) || list.ValueKind != JsonValueKind.Array)
        {
            return fields;
        }

        foreach (var item in list.EnumerateArray().Take(30))
        {
            var name = NotName().Replace(item.TryGetProperty("name", out var n) ? n.GetString() ?? string.Empty : string.Empty, string.Empty);
            if (name.Length == 0 || !char.IsLetter(name[0]) || fields.Any(f => Same(f.Name, name)))
            {
                continue;
            }

            var type = item.TryGetProperty("type", out var t) && Enum.TryParse<ExtractionFieldType>(t.GetString(), out var parsed) && parsed != ExtractionFieldType.Enum
                ? parsed
                : ExtractionFieldType.Text;
            var nested = type == ExtractionFieldType.Items && depth == 0 ? Fields(item, depth + 1) : null;
            fields.Add(new ExtractionField
            {
                Name = name.Length > 64 ? name[..64] : name,
                Label = item.TryGetProperty("label", out var l) && l.GetString() is { Length: > 0 } label ? label : name,
                Type = type == ExtractionFieldType.Items && nested is not { Count: > 0 } ? ExtractionFieldType.Text : type,
                Description = item.TryGetProperty("description", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString() : null,
                Fields = nested is { Count: > 0 } ? nested : null,
            });
        }

        return fields;
    }

    [GeneratedRegex(@"^(\w+)(?:\[(\d+)\])?(?:\.(\w+))?$")]
    private static partial Regex Path();

    [GeneratedRegex("[^A-Za-z0-9_]")]
    private static partial Regex NotName();
}
