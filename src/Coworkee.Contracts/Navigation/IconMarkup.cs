using System.Text.RegularExpressions;

namespace Coworkee.Contracts.Navigation;

/// <summary>
/// The rule for icons typed by an administrator. <c>MudIcon</c> renders a value starting with "&lt;" as SVG markup, so markup passes only as plain shapes,
/// as MudBlazor's icons are: <c>path</c>, <c>g</c>, <c>rect</c>, <c>circle</c>, <c>polygon</c>, <c>polyline</c>, <c>line</c> and <c>ellipse</c> with geometry
/// and paint attributes. Anything else (events, links, styles, scripts, images, other elements) is refused. The client shows icons through
/// <c>NavIcons.Safe</c>; the server validates stored icons with <see cref="IsPlain"/>.
/// </summary>
public static partial class IconMarkup
{
    private static readonly HashSet<string> Elements = new(StringComparer.Ordinal) { "path", "g", "rect", "circle", "polygon", "polyline", "line", "ellipse" };

    private static readonly HashSet<string> Attributes = new(StringComparer.Ordinal)
    {
        "d", "x", "y", "x1", "y1", "x2", "y2", "cx", "cy", "r", "rx", "ry", "width", "height", "points", "transform", "opacity", "fill", "fill-rule", "fill-opacity",
        "clip-rule", "stroke", "stroke-width", "stroke-linecap", "stroke-linejoin", "stroke-miterlimit", "stroke-opacity", "enable-background", "display", "class",
    };

    /// <summary>True for a font icon name (no markup) or plain SVG shapes; false for any other markup and for an empty value.</summary>
    public static bool IsPlain(string? icon)
    {
        if (string.IsNullOrWhiteSpace(icon))
        {
            return false;
        }

        if (icon.IndexOfAny(['<', '>']) < 0)
        {
            return true;
        }

        // every tag a plain shape, nothing but white space between them
        var rest = Tag().Replace(icon, m => IsShape(m) ? string.Empty : "\0");
        return string.IsNullOrWhiteSpace(rest);
    }

    private static bool IsShape(Match tag) =>
        Elements.Contains(tag.Groups["name"].Value)
        && (tag.Groups["close"].Success
            ? tag.Groups["attributes"].Value.Length == 0
            : Attribute().Matches(tag.Groups["attributes"].Value).All(a => Attributes.Contains(a.Groups["name"].Value)));

    // values without quotes, angle brackets, colons, semicolons or entities: no addresses and no styles, even in an allowed attribute
    [GeneratedRegex("""<(?<close>/)?(?<name>[A-Za-z][\w:-]*)(?<attributes>(?:\s+[\w:-]+\s*=\s*"[^"<>:;&]*")*)\s*/?>""")]
    private static partial Regex Tag();

    [GeneratedRegex("""(?<name>[\w:-]+)\s*=""")]
    private static partial Regex Attribute();
}
