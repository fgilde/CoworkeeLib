using System.Net;
using System.Text.RegularExpressions;
using Coworkee.Widgets;

namespace Coworkee.Client.Blazor.Cms.Widgets;

/// <summary>A node of a page's HTML as the page renders it.</summary>
public abstract record CmsNode;

/// <summary>Sanitized markup without web components, rendered as it is.</summary>
public sealed record CmsMarkup(string Html) : CmsNode;

/// <summary>An element that holds a web component somewhere inside: rendered as an element of its own, so the component stays in its place.</summary>
public sealed record CmsElement(string Name, IReadOnlyList<KeyValuePair<string, string>> Attributes, IReadOnlyList<CmsNode> Children) : CmsNode;

/// <summary>A registered web component of the page with its attributes (decoded; a present attribute without value is <c>""</c>).</summary>
public sealed record CmsWidgetTag(WidgetRegistration Widget, IReadOnlyDictionary<string, string?> Attributes) : CmsNode;

/// <summary>Reads a page's HTML into the tree the page renders: web components as their components, in place inside their parent elements.</summary>
public static partial class CmsWidgetSegments
{
    // elements without an end tag in HTML (the sanitizer writes them as <br>, without a slash)
    private static readonly HashSet<string> Void = new(StringComparer.OrdinalIgnoreCase)
        { "area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "source", "track", "wbr" };

    /// <summary>
    /// The nodes of <paramref name="sanitizedHtml"/>, the server's output (well-formed, attributes in double quotes and encoded). Every element of a
    /// registered tag becomes a <see cref="CmsWidgetTag"/> (its inner content is dropped), every element with one inside a <see cref="CmsElement"/>,
    /// everything else stays <see cref="CmsMarkup"/> as written. Tags are read as whole tokens, so a tag name inside an attribute value or encoded
    /// text is never taken for an element.
    /// </summary>
    public static IReadOnlyList<CmsNode> Parse(string sanitizedHtml, WidgetRegistry registry)
    {
        if (string.IsNullOrEmpty(sanitizedHtml))
        {
            return [];
        }

        var widgets = registry.All.ToDictionary(w => w.Tag, StringComparer.OrdinalIgnoreCase);
        if (widgets.Count == 0)
        {
            return [new CmsMarkup(sanitizedHtml)];
        }

        var index = 0;
        return new Reader(sanitizedHtml, Tag().Matches(sanitizedHtml), widgets).Children(ref index, null, out _);
    }

    private sealed class Reader(string html, MatchCollection tags, Dictionary<string, WidgetRegistration> widgets)
    {
        // the nodes up to the end tag of parent (null: the end of the page); index then stands on that end tag, or past the last tag
        public List<CmsNode> Children(ref int index, string? parent, out bool hasWidget)
        {
            var nodes = new List<CmsNode>();
            hasWidget = false;
            var markup = index == 0 ? 0 : tags[index - 1].Index + tags[index - 1].Length;
            for (; index < tags.Count; index++)
            {
                var tag = tags[index];
                var name = tag.Groups["name"].Value;
                if (tag.Groups["close"].Success)
                {
                    if (parent is not null && name.Equals(parent, StringComparison.OrdinalIgnoreCase))
                    {
                        Flush(nodes, markup, tag.Index);
                        return nodes;
                    }

                    continue; // a stray end tag stays markup
                }

                if (widgets.TryGetValue(name, out var widget))
                {
                    Flush(nodes, markup, tag.Index);
                    nodes.Add(new CmsWidgetTag(widget, Attributes(tag.Groups["attributes"].Value)));
                    hasWidget = true;
                    // an element that is never closed ends with its start tag: the rest of the page stays
                    var end = tag.Groups["self"].Success ? index : Close(index);
                    index = end < 0 ? index : end;
                    markup = tags[index].Index + tags[index].Length;
                    continue;
                }

                if (tag.Groups["self"].Success || Void.Contains(name))
                {
                    continue;
                }

                index++;
                var children = Children(ref index, name, out var inner);
                var closed = index < tags.Count;
                if (!inner)
                {
                    // no component inside: the element stays part of the markup around it
                    if (!closed)
                    {
                        break;
                    }

                    continue;
                }

                Flush(nodes, markup, tag.Index);
                nodes.Add(new CmsElement(name, [.. Attributes(tag.Groups["attributes"].Value).Select(a => KeyValuePair.Create(a.Key, a.Value ?? string.Empty))], children));
                hasWidget = true;
                if (!closed)
                {
                    return nodes; // never closed: it ends with the page, its children hold the rest
                }

                markup = tags[index].Index + tags[index].Length;
            }

            Flush(nodes, markup, html.Length);
            return nodes;
        }

        private void Flush(List<CmsNode> nodes, int from, int to)
        {
            if (to > from)
            {
                nodes.Add(new CmsMarkup(html[from..to]));
            }
        }

        // index of the end tag of the element opened at tags[open], counting elements of the same name inside; -1 when it is never closed
        private int Close(int open)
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
