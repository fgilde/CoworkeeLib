using System.Globalization;
using System.Text.Json;
using Coworkee.Contracts.Extraction;
using Coworkee.OData.Transfer.Import;

namespace Coworkee.Extraction;

/// <summary>An extraction as a table: one row per entry of its first list (the single values repeated in each), else one row; headed by the labels.</summary>
public static class ExtractionRows
{
    public static ImportTable ToTable(DocumentExtraction extraction)
    {
        var fields = extraction.Schema.Fields;
        var single = fields.Where(f => f.Type != ExtractionFieldType.Items).ToList();
        var list = fields.FirstOrDefault(f => f.Type == ExtractionFieldType.Items);
        var columns = single.Concat(list?.Fields ?? []).ToList();
        var values = extraction.Current is { ValueKind: JsonValueKind.Object } current ? current : default;
        var head = single.Select(f => Cell(values, f.Name)).ToArray();
        var rows = new List<string?[]>();
        if (list is not null && values.ValueKind == JsonValueKind.Object && values.TryGetProperty(list.Name, out var entries) && entries.ValueKind == JsonValueKind.Array)
        {
            rows.AddRange(entries.EnumerateArray().Select(entry => head.Concat(list.Fields!.Select(f => Cell(entry, f.Name))).ToArray()));
        }
        else if (list is null)
        {
            rows.Add(head);
        }

        return new ImportTable([.. columns.Select(c => c.Label)], [.. rows.Where(r => r.Any(c => c is not null))], Typed: true, HasHeader: true);
    }

    private static string? Cell(JsonElement owner, string name) =>
        owner.ValueKind == JsonValueKind.Object && owner.TryGetProperty(name, out var value) ? value.ValueKind switch
        {
            JsonValueKind.Null or JsonValueKind.Undefined => null,
            JsonValueKind.String => value.GetString(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            JsonValueKind.Number => value.GetDecimal().ToString(CultureInfo.InvariantCulture),
            _ => value.GetRawText(),
        } : null;
}
