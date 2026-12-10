using Coworkee.Contracts.Widgets;

namespace Coworkee.Application.Html;

/// <summary>
/// Custom elements that HTML written by users may hold: each tag with the attributes it keeps. The module that registers elements (web components)
/// fills it, the modules that sanitize HTML (CMS pages) read it; neither knows the other. Tags and attribute names are case-insensitive. Only valid
/// custom element names (ASCII lower case letters, digits and hyphens: a letter first, a hyphen inside, not one of the names SVG and MathML
/// use) are accepted, so no built-in element such as
/// <c>script</c> or <c>iframe</c> can ever be allowed through here.
/// </summary>
public sealed class CustomElementOptions
{
    public Dictionary<string, HashSet<string>> Elements { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether <paramref name="tag"/> is a valid custom element name.</summary>
    public static bool IsCustomElement(string? tag) => WidgetAttributes.IsCustomElementName(tag);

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
}
