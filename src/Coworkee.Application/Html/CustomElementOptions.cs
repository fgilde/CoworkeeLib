using System.Text.RegularExpressions;

namespace Coworkee.Application.Html;

/// <summary>
/// Custom elements that HTML written by users may hold: each tag with the attributes it keeps. The module that registers elements (web components)
/// fills it, the modules that sanitize HTML (CMS pages) read it; neither knows the other. Tags and attribute names are case-insensitive. Only valid
/// custom element names (ASCII lower case letters, digits and hyphens: a letter first, a hyphen inside, not one of the names SVG and MathML
/// use) are accepted, so no built-in element such as
/// <c>script</c> or <c>iframe</c> can ever be allowed through here.
/// </summary>
public sealed partial class CustomElementOptions
{
    // names with a hyphen that SVG and MathML elements already have (HTML standard, valid custom element name)
    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
        { "annotation-xml", "color-profile", "font-face", "font-face-src", "font-face-uri", "font-face-format", "font-face-name", "missing-glyph" };

    public Dictionary<string, HashSet<string>> Elements { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether <paramref name="tag"/> is a valid custom element name.</summary>
    public static bool IsCustomElement(string? tag) => tag is not null && Name().IsMatch(tag) && !Reserved.Contains(tag);

    /// <summary>Allows <paramref name="tag"/> with <paramref name="attributes"/>, added to those it already has.</summary>
    /// <exception cref="ArgumentException"><paramref name="tag"/> is no custom element name.</exception>
    public CustomElementOptions Add(string tag, IEnumerable<string> attributes)
    {
        if (!IsCustomElement(tag))
        {
            throw new ArgumentException($"'{tag}' is no custom element name: it needs lower case ASCII letters, digits and a hyphen, a letter first, as in my-widget.", nameof(tag));
        }

        if (!Elements.TryGetValue(tag, out var known))
        {
            Elements[tag] = known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        known.UnionWith(attributes);
        return this;
    }

    // ASCII lower case only (no IgnoreCase: it lets the Kelvin sign pass for k), the same grammar as WidgetRegistry.Add and the client's tag reader
    [GeneratedRegex("^[a-z][a-z0-9]*-[a-z0-9-]*$")]
    private static partial Regex Name();
}
