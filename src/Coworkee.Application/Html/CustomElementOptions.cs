namespace Coworkee.Application.Html;

/// <summary>
/// Custom elements that HTML written by users may hold: each tag with the attributes it keeps. The module that registers elements (web components)
/// fills it, the modules that sanitize HTML (CMS pages) read it; neither knows the other. Tags and attribute names are case-insensitive.
/// </summary>
public sealed class CustomElementOptions
{
    public Dictionary<string, HashSet<string>> Elements { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Allows <paramref name="tag"/> with <paramref name="attributes"/>, added to those it already has.</summary>
    public CustomElementOptions Add(string tag, IEnumerable<string> attributes)
    {
        if (!Elements.TryGetValue(tag, out var known))
        {
            Elements[tag] = known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        known.UnionWith(attributes);
        return this;
    }
}
