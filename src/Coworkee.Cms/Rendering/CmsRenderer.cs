using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Coworkee.Application.Html;
using Coworkee.Contracts.Cms;
using Ganss.Xss;
using Markdig;

namespace Coworkee.Cms.Rendering;

/// <summary>
/// Turns a page's source into the HTML visitors get: Markdown through Markdig (HTML inside is kept), then both formats through the same sanitizer.
/// Nothing that runs survives (scripts, frames, objects, forms, event handlers, <c>javascript:</c> and <c>data:</c> addresses but images); links to other
/// sites get <c>rel="noopener noreferrer"</c>. HTML pages also keep the registered custom elements (<see cref="CustomElementOptions"/>, the web
/// components) with exactly their own attributes; Markdown pages do not. <c>class</c> (safe tokens only), <c>role</c> and <c>aria-*</c> stay on all elements; <c>id</c>, <c>name</c> and <c>data-*</c> do not.
/// </summary>
public static partial class CmsRenderer
{
    private static readonly MarkdownPipeline Markdown = new MarkdownPipelineBuilder().UseAdvancedExtensions().Build();
    private static readonly HtmlSanitizer Sanitizer = CreateSanitizer(null);
    // attributes no web component keeps, even registered: a whole document to run (an iframe's srcdoc)
    private static readonly HashSet<string> Never = new(StringComparer.OrdinalIgnoreCase) { "srcdoc" };

    // one sanitizer per set of elements: the options are configured once per host
    private static readonly ConditionalWeakTable<CustomElementOptions, HtmlSanitizer> WithElements = [];

    /// <summary>
    /// The HTML a page shows now: an HTML page rendered from its source with the web components registered now, so a page saved before one was
    /// registered (its stored render lost the tag) shows it without another save; a Markdown page as stored (it keeps no custom elements).
    /// </summary>
    // ponytail: sanitizes HTML pages on every read; store a render version with the page if reads ever get hot
    public static string Current(CmsFormat format, string content, string rendered, CustomElementOptions? elements) =>
        format == CmsFormat.Html ? Render(format, content, elements) : rendered;

    public static string Render(CmsFormat format, string content, CustomElementOptions? elements = null)
    {
        var html = format == CmsFormat.Markdown ? Markdig.Markdown.ToHtml(content, Markdown) : content;
        var sanitizer = format == CmsFormat.Html && elements is { Elements.Count: > 0 } ? WithElements.GetValue(elements, CreateSanitizer) : Sanitizer;
        var document = sanitizer.SanitizeDom(html);
        foreach (var element in document.Body!.QuerySelectorAll("[class]"))
        {
            var classes = element.GetAttribute("class")!.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Where(c => ClassToken().IsMatch(c)).ToArray();
            if (classes.Length == 0)
            {
                element.RemoveAttribute("class");
            }
            else
            {
                element.SetAttribute("class", string.Join(' ', classes));
            }
        }

        foreach (var link in document.Body.QuerySelectorAll("a[href]"))
        {
            if (IsExternal(link.GetAttribute("href")!))
            {
                link.SetAttribute("rel", "noopener noreferrer");
            }
        }

        return document.Body.InnerHtml;
    }

    // only a plain path of this site is internal; "//host", "/\host", "\host", "scheme:..." and anything unclear count as another site
    private static bool IsExternal(string href)
    {
        // browsers drop tab, CR and LF inside a URL and trim control characters and spaces around it
        var h = new string([.. href.Where(c => c is not ('\t' or '\r' or '\n'))]).Trim(Enumerable.Range(0, 33).Select(i => (char)i).ToArray()).Replace('\\', '/');
        if (h.StartsWith("//", StringComparison.Ordinal))
        {
            return true;
        }

        if (h.Length == 0 || h[0] is '#' or '?' or '/')
        {
            return false;
        }

        var end = h.IndexOfAny(['/', '?', '#']);
        return (end < 0 ? h : h[..end]).Contains(':');
    }

    private static HtmlSanitizer CreateSanitizer(CustomElementOptions? elements)
    {
        var sanitizer = new HtmlSanitizer();
        foreach (var tag in new[] { "form", "input", "button", "select", "option", "optgroup", "textarea", "keygen", "datalist", "output" })
        {
            sanitizer.AllowedTags.Remove(tag);
        }

        // id and name would let a page overwrite document properties (DOM clobbering)
        sanitizer.AllowedAttributes.Remove("id");
        sanitizer.AllowedAttributes.Remove("name");
        // role and aria-* are accessibility, no data-* (widget data injection); class values are filtered to safe tokens in Render
        sanitizer.AllowedAttributes.Add("role");
        sanitizer.AllowedAttributes.Add("class");
        sanitizer.RemovingAttribute += (_, e) =>
        {
            if (e.Reason == RemoveReason.NotAllowedAttribute && AriaAttribute().IsMatch(e.Attribute.Name))
            {
                e.Cancel = true;
            }
        };
        sanitizer.AllowedSchemes.Add("mailto");
        sanitizer.AllowedSchemes.Add("tel");
        // pasted images stay; data: anywhere else (links, frames, styles) is dropped
        sanitizer.FilterUrl += (_, e) =>
        {
            if (e.Tag.TagName == "IMG" && e.OriginalUrl.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase))
            {
                e.SanitizedUrl = e.OriginalUrl;
            }
        };

        if (elements is not null)
        {
            AllowElements(sanitizer, elements);
        }

        return sanitizer;
    }

    // only the attributes the sanitizer does not know are kept back: a URL or a style it refuses stays refused, and so do event handlers and script addresses
    private static void AllowElements(HtmlSanitizer sanitizer, CustomElementOptions elements)
    {
        // only custom element names: a built-in element (script, iframe) never gets in this way, even through a hand-filled dictionary
        foreach (var tag in elements.Elements.Keys.Where(CustomElementOptions.IsCustomElement))
        {
            sanitizer.AllowedTags.Add(tag);
        }

        sanitizer.RemovingAttribute += (_, e) =>
        {
            if (e.Reason == RemoveReason.NotAllowedAttribute
                && elements.Elements.TryGetValue(e.Tag.LocalName, out var attributes)
                && attributes.Contains(e.Attribute.Name)
                && CustomElementOptions.IsCustomElement(e.Tag.LocalName)
                && !EventHandler().IsMatch(e.Attribute.Name)
                && !Never.Contains(e.Attribute.Name)
                && !IsScriptAddress(e.Attribute.Value))
            {
                e.Cancel = true;
            }
        };
    }

    // what browsers would run as an address, also with tabs, line breaks or control characters inside or in front
    private static bool IsScriptAddress(string value)
    {
        var plain = new string([.. value.Where(c => c > ' ')]).ToLowerInvariant();
        return plain.StartsWith("javascript:", StringComparison.Ordinal) || plain.StartsWith("vbscript:", StringComparison.Ordinal)
            || plain.StartsWith("data:", StringComparison.Ordinal);
    }

    // event handler attributes (onclick, onload): letters only, so a parameter such as only-mine stays
    [GeneratedRegex("^on[a-z]*$", RegexOptions.IgnoreCase)]
    private static partial Regex EventHandler();

    [GeneratedRegex("^aria-[a-z]+$")]
    private static partial Regex AriaAttribute();

    // a class token: letters, digits, - _ : (Tailwind-style variants); anything else is dropped
    [GeneratedRegex("^[A-Za-z0-9_:-]+$")]
    private static partial Regex ClassToken();
}
