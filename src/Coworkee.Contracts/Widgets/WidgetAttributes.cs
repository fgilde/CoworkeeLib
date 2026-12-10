using System.Globalization;
using System.Text.Json;
using System.Text;
using System.Text.RegularExpressions;

namespace Coworkee.Contracts.Widgets;

/// <summary>
/// The one rule set for widget attributes: names, booleans, numbers, choices and JSON. The manifest, the attribute mapper, event names and
/// the developer portal use it; the loader's <c>parse</c> in <c>cw.js</c> is its copy for the browser.
/// </summary>
public static partial class WidgetAttributes
{
    // names with a hyphen that SVG and MathML elements already have (HTML standard, valid custom element name)
    private static readonly HashSet<string> ReservedNames = new(StringComparer.Ordinal)
        { "annotation-xml", "color-profile", "font-face", "font-face-src", "font-face-uri", "font-face-format", "font-face-name", "missing-glyph" };

    /// <summary>
    /// Whether <paramref name="tag"/> is a custom element name widgets and pages use: ASCII lower case letters, digits and hyphens, a letter first and
    /// a hyphen inside, and none of the names SVG and MathML elements have (<c>font-face</c>). Registry, page sanitizer and the client's page reader
    /// share it, so no name can hide a tag from one of them.
    /// </summary>
    public static bool IsCustomElementName(string? tag) => tag is not null && CustomElementName().IsMatch(tag) && !ReservedNames.Contains(tag);

    // no IgnoreCase: it lets the Kelvin sign pass for k
    [GeneratedRegex("^[a-z][a-z0-9]*-[a-z0-9-]*$")]
    private static partial Regex CustomElementName();

    /// <summary><c>PageSize</c> -> <c>page-size</c>, <c>ShipmentSelected</c> -> <c>shipment-selected</c>.</summary>
    public static string Kebab(string pascalName)
    {
        // a dash before an upper-case letter that follows a lower-case letter or a digit, like /([a-z0-9])([A-Z])/ in cw.js; a loop, not a Regex,
        // since the widgets call it in the browser and that assembly costs them 37 KB of download
        var kebab = new StringBuilder(pascalName.Length + 4);
        for (var i = 0; i < pascalName.Length; i++)
        {
            if (i > 0 && char.IsAsciiLetterUpper(pascalName[i]) && (char.IsAsciiLetterLower(pascalName[i - 1]) || char.IsAsciiDigit(pascalName[i - 1]))) kebab.Append('-');
            kebab.Append(char.ToLowerInvariant(pascalName[i]));
        }

        return kebab.ToString();
    }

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
}
