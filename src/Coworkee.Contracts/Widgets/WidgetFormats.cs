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

    /// <summary>The groups of an <see cref="ODataGroups"/> text, trimmed; entries without a name or without a colon are left out.</summary>
    public static List<(string Name, string[] Columns)> ParseGroups(string? text) =>
        [.. (text ?? "").Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(g => g.Split(':', 2, StringSplitOptions.TrimEntries))
            .Where(g => g.Length == 2 && g[0].Length > 0)
            .Select(g => (g[0], g[1].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)))];

    /// <summary>The text of groups for an <see cref="ODataGroups"/> attribute; groups without a name or columns are left out, none gives null.</summary>
    public static string? FormatGroups(IEnumerable<(string Name, IEnumerable<string> Columns)> groups) =>
        string.Join(';', groups.Where(g => g.Name.Trim().Length > 0 && g.Columns.Any())
            .Select(g => g.Name.Trim().Replace(';', ',').Replace(':', ' ') + ":" + string.Join(',', g.Columns))) is { Length: > 0 } text ? text : null;
}
