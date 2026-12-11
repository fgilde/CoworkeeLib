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
    public void Class_role_and_aria_stay()
    {
        var html = Html("<div class=\"hero md:flex-row\" role=\"region\" aria-label=\"Intro\" aria-hidden=\"true\">a</div>");
        html.ShouldBe("<div class=\"hero md:flex-row\" role=\"region\" aria-label=\"Intro\" aria-hidden=\"true\">a</div>");
    }

    [Fact]
    public void Id_data_style_and_handlers_go_while_class_stays()
    {
        var html = Html("<p id=\"x\" data-set=\"s\" style=\"width:expression(1)\" onclick=\"a()\" class=\"ok\">a</p>");
        html.ShouldBe("<p class=\"ok\">a</p>");
    }

    [Fact]
    public void Bad_class_tokens_are_dropped()
    {
        Html("<p class=\"a b&quot;c d{e} f&lt;g x_y-1:z\">a</p>").ShouldBe("<p class=\"a x_y-1:z\">a</p>");
        Html("<p class=\"{}\">a</p>").ShouldBe("<p>a</p>");
    }

    [Fact]
    public void Markdown_keeps_classes_from_raw_html() =>
        CmsRenderer.Render(CmsFormat.Markdown, "<div class=\"box\" data-x=\"1\" aria-label=\"n\">hi</div>").ShouldContain("<div class=\"box\" aria-label=\"n\">hi</div>");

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

    // two web components with dangerous attribute names registered on purpose: what a careless catalog could hold
    private static readonly CustomElementOptions Two = new CustomElementOptions()
        .Add("cw-a", ["set", "href", "src", "srcdoc", "formaction", "only-mine"])
        .Add("cw-b", ["mode"]);

    private static string WithTwo(string content) => CmsRenderer.Render(CmsFormat.Html, content, Two);

    [Fact]
    public void An_attribute_of_one_widget_is_removed_on_another()
    {
        WithTwo("<cw-b set=\"x\" mode=\"m\"></cw-b><cw-a set=\"x\" mode=\"m\"></cw-a>").ShouldBe("<cw-b mode=\"m\"></cw-b><cw-a set=\"x\"></cw-a>");
    }

    [Theory]
    [InlineData("<cw-a set=\"JAVASCRIPT:alert(1)\"></cw-a>")]
    [InlineData("<cw-a set=\"&#106;avascript:alert(1)\"></cw-a>")]
    [InlineData("<cw-a set=\"&#x6A;&#x61;vascript&colon;alert(1)\"></cw-a>")]
    [InlineData("<cw-a set=\"javascript:alert(1)\"></cw-a>")]
    [InlineData("<cw-a href=\"javascript:alert(1)\"></cw-a>")]
    [InlineData("<cw-a href=\"JaVaScRiPt:alert(1)\"></cw-a>")]
    [InlineData("<cw-a src=\"javascript:alert(1)\"></cw-a>")]
    [InlineData("<cw-a formaction=\"javascript:alert(1)\"></cw-a>")]
    [InlineData("<cw-a srcdoc=\"&lt;script&gt;alert(1)&lt;/script&gt;\"></cw-a>")]
    [InlineData("<cw-a srcdoc=\"plain text\"></cw-a>")]
    public void Script_in_any_spelling_never_survives_on_a_widget(string content) =>
        WithTwo(content).ShouldBe("<cw-a></cw-a>");

    [Fact]
    public void A_registered_address_attribute_keeps_a_safe_address()
    {
        WithTwo("<cw-a href=\"https://example.com/x\"></cw-a>").ShouldBe("<cw-a href=\"https://example.com/x\"></cw-a>");
    }

    [Theory]
    [InlineData("<cw-a style=\"background:url(javascript:alert(1))\"></cw-a>")]
    [InlineData("<cw-a style=\"background:url(data:text/html,x)\"></cw-a>")]
    [InlineData("<cw-a style=\"background:url('JAVASCRIPT:alert(1)')\"></cw-a>")]
    public void Style_on_a_widget_holds_no_script_address(string content)
    {
        var html = WithTwo(content);

        html.ShouldStartWith("<cw-a");
        html.ShouldNotContain("javascript", Case.Insensitive);
        html.ShouldNotContain("data:");
    }

    [Theory]
    [InlineData("<svg><cw-a set=\"x\"></cw-a></svg><p>after</p>")]
    [InlineData("<math><cw-a set=\"x\"></cw-a></math><p>after</p>")]
    [InlineData("<svg><foreignObject><cw-a set=\"x\"></cw-a></foreignObject></svg><p>after</p>")]
    public void A_widget_inside_svg_or_math_goes_with_its_parent(string content) =>
        WithTwo(content).ShouldBe("<p>after</p>");

    [Fact]
    public void Only_event_handler_names_are_blocked_not_every_name_starting_with_on()
    {
        WithTwo("<cw-a only-mine=\"\" set=\"x\"></cw-a>").ShouldBe("<cw-a only-mine=\"\" set=\"x\"></cw-a>");
        CmsRenderer.Render(CmsFormat.Html, "<cw-x onclick=\"a()\" ONLOAD=\"b()\" onpointerdown=\"c()\"></cw-x>", new CustomElementOptions().Add("cw-x", ["onclick", "onload", "onpointerdown"]))
            .ShouldBe("<cw-x></cw-x>");
    }

    [Theory]
    [InlineData("script")]
    [InlineData("iframe")]
    [InlineData("object")]
    [InlineData("-x")]
    [InlineData("1-x")]
    [InlineData("font-face")]
    [InlineData("annotation-xml")]
    [InlineData("cw_a-b")]
    [InlineData("cw.a-b")]
    [InlineData("cKw-a")]
    [InlineData("CW-X")]
    [InlineData("cw-é")]
    [InlineData("")]
    public void Only_custom_element_names_can_be_allowed(string tag)
    {
        Should.Throw<ArgumentException>(() => new CustomElementOptions().Add(tag, ["src"]));
        CustomElementOptions.IsCustomElement(tag).ShouldBeFalse();
    }

    [Fact]
    public void A_built_in_element_put_into_the_options_by_hand_stays_stripped()
    {
        var options = new CustomElementOptions();
        options.Elements["script"] = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "src" };
        options.Elements["iframe"] = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "src", "srcdoc" };
        options.Add("cw-ok", []);

        var html = CmsRenderer.Render(CmsFormat.Html, "<script src=\"https://x.test/a.js\"></script><iframe src=\"https://x.test\"></iframe><cw-ok></cw-ok>", options);

        html.ShouldBe("<cw-ok></cw-ok>");
    }

    // a name outside the grammar never gets in, so its attribute value (where < and > stay raw) never reaches the page reader
    [Fact]
    public void A_widget_name_outside_the_grammar_put_in_by_hand_stays_stripped()
    {
        var options = new CustomElementOptions().Add("cw-test", ["set"]);
        options.Elements["cw_a-b"] = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "set" };

        var html = CmsRenderer.Render(CmsFormat.Html, "<cw_a-b set=\"<cw-test></cw-test><img src=x onerror=alert(1)>\"></cw_a-b><p>after</p>", options);

        html.ShouldBe("<p>after</p>");
    }
}
