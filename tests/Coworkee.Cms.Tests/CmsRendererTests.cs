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
}
