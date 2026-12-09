using Coworkee.Application.Html;
using Coworkee.Cms.Rendering;
using Coworkee.Contracts.Cms;

namespace Coworkee.Cms.Tests;

public sealed class CmsRendererTests
{
    private static string Html(string content) => CmsRenderer.Render(CmsFormat.Html, content);

    [Theory]
    [InlineData("<object data=\"x.swf\"></object>", "<object")]
    [InlineData("<embed src=\"x.swf\">", "<embed")]
    [InlineData("<iframe src=\"https://x.test\"></iframe>", "<iframe")]
    [InlineData("<form action=\"/x\"><button>go</button></form>", "<form")]
    [InlineData("<p style=\"width:expression(alert(1))\">a</p>", "expression")]
    [InlineData("<p style=\"background:url(javascript:alert(1))\">a</p>", "javascript")]
    [InlineData("<a href=\"data:text/html,x\">a</a>", "data:")]
    [InlineData("<a href=\"jav&#x09;ascript:alert(1)\">a</a>", "script:")]
    [InlineData("<a href=\"java&#x0A;script:alert(1)\">a</a>", "script:")]
    [InlineData("<a href=\"&#x01;javascript:alert(1)\">a</a>", "script:")]
    [InlineData("<h1 id=\"cookie\" name=\"x\">a</h1><a name=\"y\">b</a>", " id=")]
    [InlineData("<h1 id=\"cookie\" name=\"x\">a</h1><a name=\"y\">b</a>", " name=")]
    public void Dangerous_markup_does_not_survive(string content, string forbidden) =>
        Html(content).ShouldNotContain(forbidden, Case.Insensitive);

    [Fact]
    public void Data_images_stay_in_img_src() =>
        Html("<img src=\"data:image/png;base64,iVBORw0KGgo=\">").ShouldContain("src=\"data:image/png;base64,iVBORw0KGgo=\"");

    [Theory]
    [InlineData("//host.test/x")]
    [InlineData("/&#x09;/host.test/x")]
    [InlineData("/&#x0A;/host.test/x")]
    [InlineData(" &#x09;//host.test/x")]
    [InlineData("/\\host.test/x")]
    [InlineData("\\\\host.test/x")]
    [InlineData("https://host.test")]
    [InlineData("HTTP://host.test")]
    [InlineData("mailto:a@host.test")]
    public void Links_to_other_sites_get_rel(string href) =>
        Html($"<a href=\"{href}\">a</a>").ShouldContain("rel=\"noopener noreferrer\"");

    [Theory]
    [InlineData("/pages/help")]
    [InlineData("help/x")]
    [InlineData("#top")]
    [InlineData("?q=1")]
    public void Links_of_this_site_stay_plain(string href) =>
        Html($"<a href=\"{href}\">a</a>").ShouldNotContain("rel=");

    [Theory]
    [InlineData("Line one  \nLine two")]
    [InlineData("Line one  \r\nLine two")]
    [InlineData("Line one\\\nLine two")]
    public void Markdown_hard_breaks_become_line_breaks(string content) =>
        CmsRenderer.Render(CmsFormat.Markdown, content).ShouldBe("<p>Line one<br>\nLine two</p>\n");

    private static readonly CustomElementOptions Widgets = new CustomElementOptions().Add("cw-data-table", ["set", "dense", "group", "class"]);

    private static string WithWidgets(string content, CmsFormat format = CmsFormat.Html) => CmsRenderer.Render(format, content, Widgets);

    [Fact]
    public void Registered_widget_tags_and_their_attributes_survive_in_html_pages()
    {
        var html = WithWidgets("<cw-data-table set=\"Products\" dense onclick=\"x()\" style=\"color:red\"></cw-data-table>");

        html.ShouldStartWith("<cw-data-table");
        html.ShouldContain("set=\"Products\"");
        html.ShouldContain("dense=\"\"");
        html.ShouldNotContain("onclick");
        // style follows the sanitizer's own rule, as on every element
        var paragraph = Html("<p style=\"color:red\">a</p>");
        html.ShouldContain(paragraph[paragraph.IndexOf(" style=", StringComparison.Ordinal)..paragraph.IndexOf('>')]);
    }

    [Fact]
    public void Unknown_tags_stay_stripped()
    {
        var html = WithWidgets("<cw-unknown a=\"1\"></cw-unknown><script>alert(1)</script><cw-data-table set=\"P\" bogus=\"1\"></cw-data-table>");

        html.ShouldNotContain("cw-unknown");
        html.ShouldNotContain("script");
        html.ShouldNotContain("bogus");
        html.ShouldContain("<cw-data-table set=\"P\"></cw-data-table>");
    }

    [Theory]
    [InlineData("<cw-data-table set=\"javascript:alert(1)\"></cw-data-table>")]
    [InlineData("<cw-data-table set=\" java&#x09;script:alert(1)\"></cw-data-table>")]
    [InlineData("<cw-data-table set=\"data:text/html,x\"></cw-data-table>")]
    [InlineData("<cw-data-table set=\"vbscript:x\"></cw-data-table>")]
    public void A_registered_attribute_with_a_script_address_is_dropped(string content) =>
        WithWidgets(content).ShouldBe("<cw-data-table></cw-data-table>");

    [Fact]
    public void An_event_attribute_is_never_allowed_even_when_registered()
    {
        var options = new CustomElementOptions().Add("cw-x", ["onload", "set"]);

        CmsRenderer.Render(CmsFormat.Html, "<cw-x onload=\"alert(1)\" set=\"a\"></cw-x>", options).ShouldBe("<cw-x set=\"a\"></cw-x>");
    }

    [Fact]
    public void Markdown_pages_keep_stripping_widget_tags()
    {
        WithWidgets("Text\n\n<cw-data-table set=\"P\"></cw-data-table>", CmsFormat.Markdown).ShouldNotContain("cw-data-table");
        // and without the registry nothing changes for HTML either
        Html("<cw-data-table set=\"P\"></cw-data-table>").ShouldNotContain("cw-data-table");
    }
}
