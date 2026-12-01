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

    private static bool IsExternal(string href) =>
        href.StartsWith("//", StringComparison.Ordinal) || href.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || href.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

    private static HtmlSanitizer CreateSanitizer()
    {
        var sanitizer = new HtmlSanitizer();
        foreach (var tag in new[] { "form", "input", "button", "select", "option", "optgroup", "textarea", "keygen", "datalist", "output" })
        {
            sanitizer.AllowedTags.Remove(tag);
        }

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
