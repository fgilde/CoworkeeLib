using System.Text.RegularExpressions;

namespace Coworkee.Client.Blazor.Navigation;

/// <summary>
/// Icons typed by an administrator (settings of the navigation and the app bar). <c>MudIcon</c> renders a value starting with "&lt;" as SVG markup, so markup
/// passes only as plain shapes, as MudBlazor's icons are: <c>path</c>, <c>g</c>, <c>rect</c>, <c>circle</c>, <c>polygon</c>, <c>polyline</c>, <c>line</c> and
/// <c>ellipse</c> with geometry and paint attributes. Anything else (events, links, styles, scripts, images, other elements) gives the fallback.
/// </summary>
public static partial class NavIcons
{
    private static readonly HashSet<string> Elements = new(StringComparer.Ordinal) { "path", "g", "rect", "circle", "polygon", "polyline", "line", "ellipse" };

    private static readonly HashSet<string> Attributes = new(StringComparer.Ordinal)
    {
        "d", "x", "y", "x1", "y1", "x2", "y2", "cx", "cy", "r", "rx", "ry", "width", "height", "points", "transform", "opacity", "fill", "fill-rule", "fill-opacity",
        "clip-rule", "stroke", "stroke-width", "stroke-linecap", "stroke-linejoin", "stroke-miterlimit", "stroke-opacity", "enable-background", "display", "class",
    };

    /// <summary><paramref name="icon"/> when it is a plain icon (a font icon name or plain SVG shapes), otherwise <paramref name="fallback"/>.</summary>
    public static string Safe(string? icon, string fallback)
    {
        if (string.IsNullOrWhiteSpace(icon))
        {
            return fallback;
        }

        if (icon.IndexOfAny(['<', '>']) < 0)
        {
            return icon;
        }

        // every tag a plain shape, nothing but white space between them
        var rest = Tag().Replace(icon, m => IsShape(m) ? string.Empty : "\0");
        return string.IsNullOrWhiteSpace(rest) ? icon : fallback;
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
