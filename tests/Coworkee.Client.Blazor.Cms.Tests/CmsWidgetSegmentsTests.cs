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
}
