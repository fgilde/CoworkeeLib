using Coworkee.Contracts.Cms;
using Ganss.Xss;
using Markdig;

namespace Coworkee.Cms.Rendering;

/// <summary>
/// Turns a page's source into the HTML visitors get: Markdown through Markdig (HTML inside is kept), then both formats through the same sanitizer.
/// Nothing that runs survives (scripts, frames, objects, forms, event handlers, <c>javascript:</c> and <c>data:</c> addresses but images); links to other
/// sites get <c>rel="noopener noreferrer"</c>.
/// </summary>
public static class CmsRenderer
{
    private static readonly MarkdownPipeline Markdown = new MarkdownPipelineBuilder().UseAdvancedExtensions().Build();
    private static readonly HtmlSanitizer Sanitizer = CreateSanitizer();

    public static string Render(CmsFormat format, string content)
    {
        var html = format == CmsFormat.Markdown ? Markdig.Markdown.ToHtml(content, Markdown) : content;
        var document = Sanitizer.SanitizeDom(html);
        foreach (var link in document.Body!.QuerySelectorAll("a[href]"))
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

    private static HtmlSanitizer CreateSanitizer()
    {
        var sanitizer = new HtmlSanitizer();
        foreach (var tag in new[] { "form", "input", "button", "select", "option", "optgroup", "textarea", "keygen", "datalist", "output" })
        {
            sanitizer.AllowedTags.Remove(tag);
        }

        // id and name would let a page overwrite document properties (DOM clobbering)
        sanitizer.AllowedAttributes.Remove("id");
        sanitizer.AllowedAttributes.Remove("name");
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
        return sanitizer;
    }
}
