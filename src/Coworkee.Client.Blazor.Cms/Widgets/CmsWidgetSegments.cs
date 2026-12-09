using System.Net;
using System.Text.RegularExpressions;
using Coworkee.Widgets;

namespace Coworkee.Client.Blazor.Cms.Widgets;

/// <summary>A piece of a page's HTML: markup as it is, or a web component rendered as its component.</summary>
public abstract record CmsSegment;

/// <summary>Sanitized markup, rendered as it is.</summary>
public sealed record CmsMarkup(string Html) : CmsSegment;

/// <summary>A registered web component of the page with its attributes (decoded; a present attribute without value is <c>""</c>).</summary>
public sealed record CmsWidgetTag(WidgetRegistration Widget, IReadOnlyDictionary<string, string?> Attributes) : CmsSegment;

/// <summary>Cuts a page's HTML at the elements of registered web components, so the page renders each one as its own component.</summary>
public static partial class CmsWidgetSegments
{
    /// <summary>
    /// The segments of <paramref name="sanitizedHtml"/>, the server's output (well-formed, attributes in double quotes and encoded): every
    /// <c>&lt;tag …&gt;…&lt;/tag&gt;</c> or <c>&lt;tag … /&gt;</c> of a registered tag becomes a <see cref="CmsWidgetTag"/>, its inner content is
    /// dropped. Tags are read as whole tokens, so a tag name inside an attribute value or encoded text is never taken for an element.
    /// </summary>
    public static IReadOnlyList<CmsSegment> Split(string sanitizedHtml, WidgetRegistry registry)
    {
        var widgets = registry.All.ToDictionary(w => w.Tag, StringComparer.OrdinalIgnoreCase);
        var segments = new List<CmsSegment>();
        if (widgets.Count == 0 || string.IsNullOrEmpty(sanitizedHtml))
        {
            return string.IsNullOrEmpty(sanitizedHtml) ? segments : [new CmsMarkup(sanitizedHtml)];
        }

        var tags = Tag().Matches(sanitizedHtml);
        var position = 0;
        for (var i = 0; i < tags.Count; i++)
        {
            var tag = tags[i];
            if (tag.Groups["close"].Success || !widgets.TryGetValue(tag.Groups["name"].Value, out var widget))
            {
                continue;
            }

            var end = tag.Groups["self"].Success ? i : Close(tags, i);
            if (tag.Index > position)
            {
                segments.Add(new CmsMarkup(sanitizedHtml[position..tag.Index]));
            }

            segments.Add(new CmsWidgetTag(widget, Attributes(tag.Groups["attributes"].Value)));
            // an element that is never closed ends with its start tag: the rest of the page stays
            position = end < 0 ? tag.Index + tag.Length : tags[end].Index + tags[end].Length;
            i = end < 0 ? i : end;
        }

        if (position < sanitizedHtml.Length)
        {
            segments.Add(new CmsMarkup(sanitizedHtml[position..]));
        }

        return segments;
    }

    // index of the end tag of the element opened at tags[open], counting elements of the same name inside; -1 when it is never closed
    private static int Close(MatchCollection tags, int open)
    {
        var name = tags[open].Groups["name"].Value;
        var depth = 0;
        for (var k = open; k < tags.Count; k++)
        {
            if (!tags[k].Groups["name"].Value.Equals(name, StringComparison.OrdinalIgnoreCase) || tags[k].Groups["self"].Success)
            {
                continue;
            }

            depth += tags[k].Groups["close"].Success ? -1 : 1;
            if (depth == 0)
            {
                return k;
            }
        }

        return -1;
    }

    private static Dictionary<string, string?> Attributes(string text)
    {
        var attributes = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (Match attribute in Attribute().Matches(text))
        {
            attributes[attribute.Groups["name"].Value] = attribute.Groups["value"].Success ? WebUtility.HtmlDecode(attribute.Groups["value"].Value) : string.Empty;
        }

        return attributes;
    }

    // a whole tag: its attributes with their quoted values (which may hold '>' or a tag name), so the next match starts after it
    [GeneratedRegex("""<(?<close>/)?(?<name>[a-zA-Z][a-zA-Z0-9-]*)(?<attributes>(?:\s+[^\s"'>/=]+(?:\s*=\s*(?:"[^"]*"|'[^']*'))?)*)\s*(?<self>/)?>""")]
    private static partial Regex Tag();

    [GeneratedRegex("""(?<name>[^\s"'>/=]+)(?:\s*=\s*(?:"(?<value>[^"]*)"|'(?<value>[^']*)'))?""")]
    private static partial Regex Attribute();
}
