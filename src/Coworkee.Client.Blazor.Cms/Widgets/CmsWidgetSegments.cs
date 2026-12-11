using System.Net;
using System.Text.RegularExpressions;
using Coworkee.Contracts.Widgets;
using Coworkee.Client.Blazor.Components.Widgets;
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

    /// <summary>The deepest nesting of elements around a web component the page renders as elements; deeper pages render as markup.</summary>
    public const int MaxDepth = 256;

    /// <summary>
    /// The nodes of <paramref name="sanitizedHtml"/>, the server's output (well-formed, attributes in double quotes and encoded). Every element of a
    /// registered tag becomes a <see cref="CmsWidgetTag"/> (its inner content is dropped), every element with one inside a <see cref="CmsElement"/>,
    /// everything else stays <see cref="CmsMarkup"/> as written. Tags are read as whole tokens, so a tag name inside an attribute value or encoded
    /// text is never taken for an element.
    /// </summary>
    /// <remarks>
    /// Fails closed: sanitized text holds no raw <c>&lt;</c> outside tags (no raw text elements are allowed), so a <c>&lt;</c> between the tags
    /// it reads means a tag it cannot read (a name outside the widget grammar, whose attribute values may hold tags). The page then renders as one
    /// piece of markup without components, which is safe: the server sanitized it. Nesting deeper than <see cref="MaxDepth"/> does the same.
    /// </remarks>
    public static IReadOnlyList<CmsNode> Parse(string sanitizedHtml, WidgetRegistry registry)
    {
        if (string.IsNullOrEmpty(sanitizedHtml))
        {
            return [];
        }

        var whole = new CmsNode[] { new CmsMarkup(sanitizedHtml) };
        var widgets = registry.All.ToDictionary(w => w.Tag, StringComparer.OrdinalIgnoreCase);
        if (widgets.Count == 0)
        {
            return whole;
        }

        var tags = Tag().Matches(sanitizedHtml);
        return Readable(sanitizedHtml, tags) && Read(sanitizedHtml, tags, widgets) is { } nodes ? nodes : whole;
    }

    // no '<' outside the tags read
    private static bool Readable(string html, MatchCollection tags)
    {
        var position = 0;
        foreach (Match tag in tags)
        {
            if (html.AsSpan(position, tag.Index - position).Contains('<'))
            {
                return false;
            }

            position = tag.Index + tag.Length;
        }

        return !html.AsSpan(position).Contains('<');
    }

    // one pass with a stack of open elements (no recursion: a deeply nested page must not end the app); null when nested deeper than MaxDepth
    private static List<CmsNode>? Read(string html, MatchCollection tags, Dictionary<string, WidgetRegistration> widgets)
    {
        var stack = new Stack<Open>();
        stack.Push(new Open(null, null, null, 0));
        for (var index = 0; index < tags.Count; index++)
        {
            var tag = tags[index];
            var name = tag.Groups["name"].Value;
            var top = stack.Peek();
            var closing = tag.Groups["close"].Success;
            if (top.Widget is { } inside)
            {
                // inside a web component: its content is dropped, only elements of its own name count
                if (name.Equals(inside.Tag, StringComparison.OrdinalIgnoreCase) && !tag.Groups["self"].Success)
                {
                    top.Depth += closing ? -1 : 1;
                    if (top.Depth == 0)
                    {
                        stack.Pop();
                        var parent = stack.Peek();
                        parent.Flush(html, top.Tag!.Index);
                        parent.Add(new CmsWidgetTag(inside, Attributes(top.Tag.Groups["attributes"].Value)));
                        parent.Markup = tag.Index + tag.Length;
                    }
                }

                continue;
            }

            if (closing)
            {
                if (top.Name is not null && name.Equals(top.Name, StringComparison.OrdinalIgnoreCase))
                {
                    stack.Pop();
                    top.Flush(html, tag.Index);
                    Close(stack.Peek(), top, html, tag.Index + tag.Length);
                }

                continue; // a stray end tag stays markup
            }

            if (widgets.TryGetValue(name, out var widget))
            {
                if (tag.Groups["self"].Success)
                {
                    top.Flush(html, tag.Index);
                    top.Add(new CmsWidgetTag(widget, Attributes(tag.Groups["attributes"].Value)));
                    top.Markup = tag.Index + tag.Length;
                }
                else
                {
                    stack.Push(new Open(name, tag, widget, tag.Index + tag.Length) { Depth = 1 });
                }

                continue;
            }

            if (!tag.Groups["self"].Success && !Void.Contains(name))
            {
                if (stack.Count > MaxDepth)
                {
                    return null;
                }

                stack.Push(new Open(name, tag, null, tag.Index + tag.Length));
            }
        }

        // what is never closed ends with the page; a web component that is never closed ends with its start tag, the rest stays
        while (stack.Count > 1)
        {
            var open = stack.Pop();
            var parent = stack.Peek();
            if (open.Widget is { } widget)
            {
                parent.Flush(html, open.Tag!.Index);
                parent.Add(new CmsWidgetTag(widget, Attributes(open.Tag.Groups["attributes"].Value)));
                parent.Markup = open.Tag.Index + open.Tag.Length;
                continue;
            }

            open.Flush(html, html.Length);
            Close(parent, open, html, html.Length);
        }

        var root = stack.Pop();
        root.Flush(html, html.Length);
        return root.Nodes;
    }

    // an element ends: with a web component inside it becomes an element of its parent, else it stays in the parent's markup
    private static void Close(Open parent, Open element, string html, int end)
    {
        if (!element.HasWidget)
        {
            return;
        }

        parent.Flush(html, element.Tag!.Index);
        parent.Add(new CmsElement(element.Name!, [.. Attributes(element.Tag.Groups["attributes"].Value).Select(a => KeyValuePair.Create(a.Key, a.Value ?? string.Empty))], element.Nodes));
        parent.Markup = end;
    }

    // an element being read: its nodes so far and where its markup not yet added starts
    private sealed class Open(string? name, Match? tag, WidgetRegistration? widget, int markup)
    {
        public string? Name { get; } = name;

        public Match? Tag { get; } = tag;

        public WidgetRegistration? Widget { get; } = widget;

        public int Markup { get; set; } = markup;

        public int Depth { get; set; }

        public List<CmsNode> Nodes { get; } = [];

        public bool HasWidget { get; private set; }

        public void Add(CmsNode node)
        {
            Nodes.Add(node);
            HasWidget = true;
        }

        public void Flush(string html, int to)
        {
            if (to > Markup)
            {
                Nodes.Add(new CmsMarkup(html[Markup..to]));
            }

            Markup = Math.Max(Markup, to);
        }
    }

    /// <summary>
    /// The element that starts <paramref name="html"/> (e.g. a web component's tag kept by the editor): its name and its attributes, decoded, a present one
    /// without value as <c>""</c>; null when it does not start with a start tag.
    /// </summary>
    public static (string Name, IReadOnlyDictionary<string, string?> Attributes)? ReadTag(string html)
    {
        var tag = Tag().Match(html.TrimStart());
        return tag is { Success: true, Index: 0 } && !tag.Groups["close"].Success ? (tag.Groups["name"].Value, Attributes(tag.Groups["attributes"].Value)) : null;
    }

    /// <summary>
    /// The element <paramref name="html"/> starts with, its attributes of <paramref name="widget"/>'s parameters taken from <paramref name="tag"/> (the
    /// insert dialog's, encoded by <see cref="WidgetSnippet"/>); every other attribute, the children and the end tag stay as written. Without a start
    /// tag in either: <paramref name="tag"/>.
    /// </summary>
    public static string WithAttributes(string html, WidgetDto widget, string tag)
    {
        var start = Tag().Match(html);
        var edited = Tag().Match(tag);
        if (!start.Success || start.Groups["close"].Success || html[..start.Index].Trim().Length > 0 || !edited.Success)
        {
            return tag;
        }

        var own = widget.Parameters.Select(p => p.Attribute).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var kept = Attribute().Matches(start.Groups["attributes"].Value).Where(a => !own.Contains(a.Groups["name"].Value));
        var set = Attribute().Matches(edited.Groups["attributes"].Value).Where(a => own.Contains(a.Groups["name"].Value));
        return html[..start.Index] + "<" + start.Groups["name"].Value + string.Concat(kept.Concat(set).Select(a => " " + a.Value))
            + (start.Groups["self"].Success ? " />" : ">") + html[(start.Index + start.Length)..];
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
