using Coworkee.Contracts.Widgets;

namespace Coworkee.Widgets;

/// <summary>
/// What a text parameter holds, one of <see cref="WidgetFormats"/> (<c>[WidgetFormat(WidgetFormats.ODataSet)]</c>,
/// <c>[WidgetFormat(WidgetFormats.ODataColumns + "set")]</c>); the manifest's <c>format</c>, from which the editors offer the values.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class WidgetFormatAttribute(string format) : Attribute
{
    public string Format { get; } = format;
}
