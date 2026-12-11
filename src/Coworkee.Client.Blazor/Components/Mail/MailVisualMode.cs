using System.Text.RegularExpressions;

namespace Coworkee.Client.Blazor.Components.Mail;

/// <summary>
/// The visual editor rewrites markup, so it only edits the tags, attributes and styles TipTap and Quill keep (and write themselves);
/// everything else, Scriban logic included, opens as a protected chip (<see cref="MailMentionHtml"/>). Only what no chip can hold
/// opens in the source: a whole document, or an element that is never closed. In layout mode (CMS pages, TipTap with <c>TiptapLayoutModule</c>) layout
/// containers, lists, inline elements and images stay what they are with class, role, aria-* and the other attributes, so their text stays editable; an element
/// holding text and blocks side by side, event handlers and script addresses still become chips, and a page that would be one chip opens in the source.
/// </summary>
public static partial class MailVisualMode
{
    private static readonly HashSet<string> Tags = new(StringComparer.OrdinalIgnoreCase)
    {
        "p", "br", "h1", "h2", "h3", "h4", "h5", "h6", "strong", "b", "em", "i", "u", "s", "strike", "del", "span", "mark",
        "a", "ul", "ol", "li", "blockquote", "code", "pre", "sub", "sup",
    };

    private static readonly HashSet<string> Attributes = new(StringComparer.OrdinalIgnoreCase) { "href", "target", "rel", "contenteditable" };

    private static readonly HashSet<string> Styles = new(StringComparer.OrdinalIgnoreCase) { "color", "background-color", "text-align" };

    /// <summary>Containers the layout editor keeps with every attribute: as a container of blocks or of text, never of both.</summary>
    internal static readonly HashSet<string> Containers = new(StringComparer.OrdinalIgnoreCase)
    {
        "div", "section", "header", "footer", "nav", "main", "article", "aside", "figure", "figcaption", "address", "blockquote", "ul", "ol", "li",
    };

    /// <summary>Tags HTML lays out as blocks, those shown as chips included (tiptap-layout.js has the same list).</summary>
    internal static readonly HashSet<string> Blocks = new(StringComparer.OrdinalIgnoreCase)
    {
        "address", "article", "aside", "blockquote", "details", "dialog", "dd", "div", "dl", "dt", "fieldset", "figcaption", "figure", "footer", "form",
        "h1", "h2", "h3", "h4", "h5", "h6", "header", "hgroup", "hr", "li", "main", "menu", "nav", "ol", "p", "pre", "section", "summary", "table", "ul",
    };

    // the layout editor's own paragraphs, headings and rules (class, role, aria-*, ... but of the styles only the alignment), inline elements and images
    private static readonly HashSet<string> LayoutNodes = new(StringComparer.OrdinalIgnoreCase) { "p", "h1", "h2", "h3", "h4", "h5", "h6", "hr", "br" };

    private static readonly HashSet<string> LayoutElements = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "span", "small", "b", "i", "strong", "em", "u", "s", "del", "strike", "ins", "mark", "sub", "sup", "abbr", "cite", "q", "time", "kbd", "code", "dfn",
        "var", "samp", "bdi", "bdo", "img",
    };

    private static readonly HashSet<string> Addresses = new(StringComparer.OrdinalIgnoreCase) { "href", "src", "action", "formaction", "xlink:href", "srcset", "poster" };

    public static bool Allowed(string body, bool layout = false) =>
        !Document().IsMatch(body) && MailMentionHtml.Protectable(body, layout) && !(layout && MailMentionHtml.OneLayoutChip(body));

    /// <summary>Whether the editor keeps a tag with these attributes as it is.</summary>
    internal static bool Kept(string name, string attributes, bool layout = false)
    {
        if (!layout)
        {
            return Tags.Contains(name) && Attribute().Matches(attributes).All(a => KeptAttribute(a.Groups["name"].Value, Unquote(a.Groups["value"].Value)));
        }

        var own = LayoutNodes.Contains(name);
        return (own || Containers.Contains(name) || LayoutElements.Contains(name))
            && Attribute().Matches(attributes).All(a => KeptLayoutAttribute(a.Groups["name"].Value, Unquote(a.Groups["value"].Value), own));
    }

    // no event handlers and no script addresses: the editor shows the elements themselves, not a chip
    private static bool KeptLayoutAttribute(string attribute, string value, bool own) =>
        !attribute.StartsWith("on", StringComparison.OrdinalIgnoreCase)
        && !(Addresses.Contains(attribute) && ScriptAddress().IsMatch(new string([.. value.Where(c => c > ' ')])))
        && (!own || !attribute.Equals("style", StringComparison.OrdinalIgnoreCase)
            || value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).All(d => d.Split(':')[0].Trim().Equals("text-align", StringComparison.OrdinalIgnoreCase)));

    private static bool KeptAttribute(string attribute, string value) => attribute.ToLowerInvariant() switch
    {
        _ when attribute.StartsWith("data-", StringComparison.OrdinalIgnoreCase) => true,
        "style" => value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).All(d => Styles.Contains(d.Split(':')[0].Trim())),
        // mentions, and the classes Quill writes itself (ql-align-center, ql-indent-1)
        "class" => value.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(c => c == "mention" || c.StartsWith("ql-", StringComparison.Ordinal)),
        _ => Attributes.Contains(attribute),
    };

    private static string Unquote(string value) => value.Length >= 2 && value[0] is '"' or '\'' && value[^1] == value[0] ? value[1..^1] : value;

    // the head and the body of a layout have no place in an editor of the content
    [GeneratedRegex(@"<(?:html|head|body)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Document();

    [GeneratedRegex("^(?:javascript|vbscript|data):", RegexOptions.IgnoreCase)]
    private static partial Regex ScriptAddress();

    [GeneratedRegex("""(?<name>[^\s=/"']+)(?:\s*=\s*(?<value>"[^"]*"|'[^']*'|[^\s>]+))?""")]
    private static partial Regex Attribute();
}
