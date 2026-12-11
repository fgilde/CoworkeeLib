namespace Coworkee.Contracts.Widgets;

/// <summary>
/// What a text parameter holds beyond its type (<see cref="WidgetParameterDto.Format"/>), so editors can offer its values; set on a widget's parameter
/// with <c>[WidgetFormat]</c>. The loader treats every one but <see cref="Guid"/> as plain text.
/// </summary>
public static class WidgetFormats
{
    /// <summary>A key written as text; one that does not read is left out.</summary>
    public const string Guid = "guid";

    /// <summary>An OData set the user may read, e.g. <c>Products</c>.</summary>
    public const string ODataSet = "odata-set";

    /// <summary>
    /// Comma separated properties of a set, in order: the prefix, then the attribute of the parameter that names the set
    /// (<c>odata-columns:set</c>).
    /// </summary>
    public const string ODataColumns = "odata-columns:";

    /// <summary>
    /// Groups of properties of a set, <c>Group A:Name,Price;Group B:Notes</c>: the prefix, then the attribute of the parameter that names the set
    /// (<c>odata-groups:set</c>).
    /// </summary>
    public const string ODataGroups = "odata-groups:";

    /// <summary>Comma separated culture codes of languages switched on in the app, in order, e.g. <c>de,en</c>.</summary>
    public const string Languages = "languages";

    /// <summary>The attribute of the set parameter an <see cref="ODataColumns"/> or <see cref="ODataGroups"/> format names; null for any other format.</summary>
    public static string? ColumnsOf(string? format) => Suffix(format, ODataColumns) ?? Suffix(format, ODataGroups);

    private static string? Suffix(string? format, string prefix) =>
        format is { Length: > 0 } && format.StartsWith(prefix, StringComparison.Ordinal) && format.Length > prefix.Length ? format[prefix.Length..] : null;

    /// <summary>
    /// The groups of an <see cref="ODataGroups"/> text, trimmed. <c>\:</c> <c>\;</c> <c>\,</c> <c>\\</c> write the separators in names. An entry without a colon is a group
    /// without columns; one without a name is left out; groups of the same name (any case) are merged, their columns appended.
    /// </summary>
    public static List<(string Name, string[] Columns)> ParseGroups(string? text)
    {
        var result = new List<(string Name, List<string> Columns)>();
        foreach (var entry in SplitEscaped(text ?? "", ';'))
        {
            var parts = SplitEscaped(entry, ':', 2);
            var name = Unescape(parts[0].Trim());
            if (name.Length == 0) continue;
            var columns = parts.Count < 2 ? [] : SplitEscaped(parts[1], ',').Select(c => Unescape(c.Trim())).Where(c => c.Length > 0).ToList();
            if (result.FindIndex(g => string.Equals(g.Name, name, StringComparison.OrdinalIgnoreCase)) is var at and >= 0) result[at].Columns.AddRange(columns);
            else result.Add((name, columns));
        }

        return [.. result.Select(g => (g.Name, g.Columns.ToArray()))];
    }

    /// <summary>The text of groups for an <see cref="ODataGroups"/> attribute, names escaped; groups without a name are left out, none gives null.</summary>
    public static string? FormatGroups(IEnumerable<(string Name, IEnumerable<string> Columns)> groups) =>
        string.Join(';', groups.Where(g => g.Name.Trim().Length > 0).Select(g => Escape(g.Name.Trim()) + (g.Columns.Any() ? ":" + string.Join(',', g.Columns.Select(Escape)) : "")))
            is { Length: > 0 } text ? text : null;

    private static string Escape(string name) => name.Replace("\\", "\\\\").Replace(":", "\\:").Replace(";", "\\;").Replace(",", "\\,");

    private static string Unescape(string text)
    {
        var result = new System.Text.StringBuilder();
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\\' && i + 1 < text.Length) i++;
            result.Append(text[i]);
        }

        return result.ToString();
    }

    // splits at separators that are not escaped; the pieces keep their escapes; at most max pieces
    private static List<string> SplitEscaped(string text, char separator, int max = int.MaxValue)
    {
        var parts = new List<string>();
        var start = 0;
        for (var i = 0; i < text.Length && parts.Count < max - 1; i++)
        {
            if (text[i] == '\\') i++;
            else if (text[i] == separator)
            {
                parts.Add(text[start..i]);
                start = i + 1;
            }
        }

        parts.Add(text[start..]);
        return parts;
    }
}
