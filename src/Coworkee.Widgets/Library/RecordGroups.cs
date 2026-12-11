using System.Text.Json;
using Coworkee.Contracts.Widgets;

namespace Coworkee.Widgets.Library;

/// <summary>The <c>groups</c> attribute of <c>cw-record</c>: <c>Group A:Name,Price;Group B:Notes</c>.</summary>
internal static class RecordGroups
{
    /// <summary>
    /// The fields in the groups of <paramref name="groups"/>, in the group's order: columns the record does not show are dropped, a field in two groups stays in
    /// the first, the rest follows as <paramref name="other"/>; without a groups text one group <paramref name="all"/> holds them all. No empty group.
    /// </summary>
    public static List<(string Name, List<string> Fields)> Split(IEnumerable<string> fields, string? groups, string all, string other)
    {
        var rest = fields.ToList();
        var result = new List<(string, List<string>)>();
        foreach (var (name, columns) in WidgetFormats.ParseGroups(groups))
        {
            var taken = new List<string>();
            foreach (var column in columns)
            {
                if (rest.FirstOrDefault(f => string.Equals(f, column, StringComparison.OrdinalIgnoreCase)) is { } field)
                {
                    taken.Add(field);
                    rest.Remove(field);
                }
            }

            if (taken.Count > 0) result.Add((name, taken));
        }

        if (rest.Count > 0) result.Add((result.Count == 0 ? all : other, rest));
        return result;
    }

    /// <summary>No value: missing, null, empty (or blank) text, an empty list or object.</summary>
    public static bool IsEmpty(JsonElement row, string name)
    {
        if (row.ValueKind != JsonValueKind.Object) return true;
        var property = row.EnumerateObject().Cast<JsonProperty?>().FirstOrDefault(p => string.Equals(p!.Value.Name, name, StringComparison.OrdinalIgnoreCase));
        if (property is null) return true;
        var value = property.Value.Value;
        return value.ValueKind switch
        {
            JsonValueKind.Null or JsonValueKind.Undefined => true,
            JsonValueKind.String => string.IsNullOrWhiteSpace(value.GetString()),
            JsonValueKind.Array => value.GetArrayLength() == 0,
            JsonValueKind.Object => !value.EnumerateObject().Any(),
            _ => false,
        };
    }
}
