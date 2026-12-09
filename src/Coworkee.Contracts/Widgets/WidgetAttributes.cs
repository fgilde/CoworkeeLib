using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Coworkee.Contracts.Widgets;

/// <summary>
/// The one rule set for widget attributes: names, booleans, numbers, choices and JSON. The manifest, the attribute mapper, event names and
/// the developer portal use it; the loader's <c>parse</c> in <c>cw.js</c> is its copy for the browser.
/// </summary>
public static partial class WidgetAttributes
{
    /// <summary><c>PageSize</c> -> <c>page-size</c>, <c>ShipmentSelected</c> -> <c>shipment-selected</c>.</summary>
    public static string Kebab(string pascalName) => Boundary().Replace(pascalName, "$1-$2").ToLowerInvariant();

    /// <summary>Absent gives null; present gives true unless the value is <c>false</c>, so <c>&lt;x dense&gt;</c> works.</summary>
    public static bool? ParseBoolean(bool present, string? value) => present ? value != "false" : null;

    /// <summary>Invariant number; empty or not a number gives null.</summary>
    public static double? ParseNumber(string? value) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null;

    /// <summary>The choice equal to <paramref name="value"/> ignoring case, else null.</summary>
    public static string? MatchChoice(string? value, IReadOnlyList<string> choices) =>
        value is null ? null : choices.FirstOrDefault(c => string.Equals(c, value, StringComparison.OrdinalIgnoreCase));

    /// <summary>True when the value starts with <c>{</c> or <c>[</c> after trimming.</summary>
    public static bool LooksLikeJson(string? value) => value?.TrimStart() is ['{' or '[', ..];

    /// <summary>
    /// The attribute text of a value of the manifest type (<c>string|number|boolean|enum|json</c>), for snippets: boolean true gives an
    /// empty attribute, false and null give null (leave the attribute out).
    /// </summary>
    public static string? Format(string type, object? value) => value switch
    {
        null => null,
        JsonElement { ValueKind: JsonValueKind.Null or JsonValueKind.Undefined } => null,
        _ when type == "boolean" => value is true or JsonElement { ValueKind: JsonValueKind.True } ? "" : null,
        JsonElement { ValueKind: JsonValueKind.String } text => text.GetString(),
        JsonElement json => json.GetRawText(),
        _ when type == "json" => JsonSerializer.Serialize(value, value.GetType()),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString(),
    };

    [GeneratedRegex("([a-z0-9])([A-Z])")]
    private static partial Regex Boundary();
}
