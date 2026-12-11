using Coworkee.Client.Blazor.Cms.Widgets;
using Coworkee.Widgets;

namespace Coworkee.Client.Blazor.Cms.Tests;

public sealed class CmsWidgetSegmentsTests
{
    private static readonly WidgetRegistry Registry = new WidgetRegistry().Add<TestWidget>("cw-test");

    private static IReadOnlyList<CmsNode> Parse(string html) => CmsWidgetSegments.Parse(html, Registry);

    [Fact]
    public void Elements_around_a_widget_become_elements_the_rest_stays_markup()
    {
        var nodes = Parse("<h1>T</h1><div class=\"cols\"><p>a<br>b</p><cw-test page-size=\"2\" dense=\"\"></cw-test></div><p>end</p>");

        nodes.Count.ShouldBe(3);
        nodes[0].ShouldBe(new CmsMarkup("<h1>T</h1>"));
        var columns = nodes[1].ShouldBeOfType<CmsElement>();
        columns.Name.ShouldBe("div");
        columns.Attributes.ShouldBe([KeyValuePair.Create("class", "cols")]);
        columns.Children[0].ShouldBe(new CmsMarkup("<p>a<br>b</p>"));
        var widget = columns.Children[1].ShouldBeOfType<CmsWidgetTag>();
        widget.Attributes["page-size"].ShouldBe("2");
        widget.Attributes["dense"].ShouldBe(string.Empty);
        columns.Children.Count.ShouldBe(2);
        nodes[2].ShouldBe(new CmsMarkup("<p>end</p>"));
    }

    [Fact]
    public void A_widget_inside_a_paragraph_keeps_the_text_around_it()
    {
        var paragraph = Parse("<p>Before <cw-test></cw-test> after</p>").ShouldHaveSingleItem().ShouldBeOfType<CmsElement>();

        paragraph.Children[0].ShouldBe(new CmsMarkup("Before "));
        paragraph.Children[1].ShouldBeOfType<CmsWidgetTag>();
        paragraph.Children[2].ShouldBe(new CmsMarkup(" after"));
    }

    [Fact]
    public void Tag_names_in_values_and_text_are_not_elements_and_odd_markup_keeps_the_page()
    {
        Parse("<a title=\"<cw-test>\">&lt;cw-test&gt;</a>").ShouldBe([new CmsMarkup("<a title=\"<cw-test>\">&lt;cw-test&gt;</a>")]);
        // an unclosed widget ends with its start tag, an unclosed parent with the page
        var nodes = Parse("<div><cw-test><p>rest</p>");
        var div = nodes.ShouldHaveSingleItem().ShouldBeOfType<CmsElement>();
        div.Children[0].ShouldBeOfType<CmsWidgetTag>();
        div.Children[1].ShouldBe(new CmsMarkup("<p>rest</p>"));
        // a stray end tag stays markup
        Parse("</span><cw-test></cw-test>x")[0].ShouldBe(new CmsMarkup("</span>"));
        Parse(string.Empty).ShouldBeEmpty();
        Parse("<p>no widget</p>").ShouldBe([new CmsMarkup("<p>no widget</p>")]);
    }

    // a tag name the reader's grammar cannot read hides tags in its attribute value (the sanitizer writes < and > raw there)
    [Theory]
    [InlineData("cw_a-b")]
    [InlineData("cw.a-b")]
    [InlineData("cKw-a")]
    public void A_tag_the_reader_cannot_read_renders_the_page_as_markup_without_components(string odd)
    {
        var html = $"<{odd} set=\"<cw-test></cw-test><img src=x onerror=alert(document.domain)>\"></{odd}><cw-test></cw-test>";

        // the whole page stays one piece of markup: the img stays inside the attribute value, no component is cut out of it
        Parse(html).ShouldBe([new CmsMarkup(html)]);
        Should.Throw<ArgumentException>(() => new WidgetRegistry().Add<TestWidget>(odd));
    }

    [Theory]
    [InlineData("<p>a <!-- x --> b</p><cw-test></cw-test>")]
    [InlineData("<p>1 < 2</p><cw-test></cw-test>")]
    public void Any_raw_less_than_outside_the_tags_read_renders_the_page_as_markup(string html) =>
        Parse(html).ShouldBe([new CmsMarkup(html)]);

    [Theory]
    [InlineData("CW-Test")]
    [InlineData("cw-te_st")]
    [InlineData("1cw-x")]
    [InlineData("cwx")]
    [InlineData("cw-é")]
    [InlineData("font-face")]
    [InlineData("annotation-xml")]
    public void Widget_tags_are_lower_case_ascii_with_a_hyphen(string tag)
    {
        WidgetRegistry.IsTag(tag).ShouldBeFalse();
        Should.Throw<ArgumentException>(() => new WidgetRegistry().Add<TestWidget>(tag));
    }

    // deep nesting must not overflow the stack of the browser: every visitor and the editor would lose the app
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_page_nested_50000_levels_deep_renders_as_markup(bool closed)
    {
        const int depth = 50_000;
        var html = string.Concat(Enumerable.Repeat("<div>", depth)) + "<cw-test></cw-test>" + (closed ? string.Concat(Enumerable.Repeat("</div>", depth)) : string.Empty);

        Parse(html).ShouldBe([new CmsMarkup(html)]);
    }

    [Fact]
    public void Nesting_up_to_the_limit_keeps_the_component_in_place()
    {
        var depth = CmsWidgetSegments.MaxDepth;
        var html = string.Concat(Enumerable.Repeat("<div>", depth)) + "<cw-test></cw-test>" + string.Concat(Enumerable.Repeat("</div>", depth));

        var node = Parse(html).ShouldHaveSingleItem();
        for (var level = 0; level < depth; level++)
        {
            node = node.ShouldBeOfType<CmsElement>().Children.ShouldHaveSingleItem();
        }

        node.ShouldBeOfType<CmsWidgetTag>();
    }

    // a chip's source back into the insert dialog
    [Fact]
    public void ReadTag_reads_the_leading_element()
    {
        var tag = CmsWidgetSegments.ReadTag(" <cw-test page-size=\"3\" title='A &amp; B' dense></cw-test>").ShouldNotBeNull();

        tag.Name.ShouldBe("cw-test");
        tag.Attributes["page-size"].ShouldBe("3");
        tag.Attributes["title"].ShouldBe("A & B");
        tag.Attributes["dense"].ShouldBe(string.Empty);
        CmsWidgetSegments.ReadTag("</cw-test>").ShouldBeNull();
        CmsWidgetSegments.ReadTag("text <cw-test></cw-test>").ShouldBeNull();
    }

    // the insert dialog knows the manifest's attributes only: the rest of the element stays as written
    [Fact]
    public void WithAttributes_rewrites_only_the_widgets_attributes()
    {
        var widget = new Coworkee.Contracts.Widgets.WidgetDto("cw-test", "Test", null, null, "Anonymous", "None",
        [
            new("PageSize", "page-size", "number", true, null, null, null),
            new("Title", "title", "string", true, null, null, null),
        ], [], []);
        const string raw = "<cw-test group=\"a\" class=\"big one\" data-x='1' page-size=\"3\" title=\"Old\" hidden><span>child</span></cw-test>";

        CmsWidgetSegments.WithAttributes(raw, widget, "<cw-test page-size=\"5\" title=\"A &amp; &quot;B&quot;\"></cw-test>")
            .ShouldBe("<cw-test group=\"a\" class=\"big one\" data-x='1' hidden page-size=\"5\" title=\"A &amp; &quot;B&quot;\"><span>child</span></cw-test>");
        // back to the defaults: the widget's attributes go, the others stay
        CmsWidgetSegments.WithAttributes(raw, widget, "<cw-test></cw-test>").ShouldBe("<cw-test group=\"a\" class=\"big one\" data-x='1' hidden><span>child</span></cw-test>");
        CmsWidgetSegments.WithAttributes("no tag", widget, "<cw-test></cw-test>").ShouldBe("<cw-test></cw-test>");
    }
}
