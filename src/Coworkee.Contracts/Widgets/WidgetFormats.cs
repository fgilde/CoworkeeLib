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

    /// <summary>Comma separated culture codes of languages switched on in the app, in order, e.g. <c>de,en</c>.</summary>
    public const string Languages = "languages";

    /// <summary>The attribute of the set parameter an <see cref="ODataColumns"/> format names; null for any other format.</summary>
    public static string? ColumnsOf(string? format) =>
        format is { Length: > 0 } && format.StartsWith(ODataColumns, StringComparison.Ordinal) && format.Length > ODataColumns.Length ? format[ODataColumns.Length..] : null;
}
