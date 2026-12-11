using System.Net;
using System.Text.RegularExpressions;
using Coworkee.Client.Blazor.Components.Mail;

namespace Coworkee.Client.Blazor.Tests;

/// <summary>Layout mode (CMS pages on TipTap): containers stay containers with their attributes, only what TipTap cannot hold becomes a chip.</summary>
public sealed partial class MailLayoutModeTests
{
    // a designed page: one root, header/main/footer with roles, cards, a step list, a link around an image and a span, a web component on a card
    private const string Page =
        """<div class="ac-page" lang="en"><header class="ac-header" role="banner"><div class="ac-column"><p class="ac-eyebrow">Help</p>""" +
        """<h1 class="ac-title">Getting started</h1><p class="ac-intro">Read <a class="ac-link" href="/help">the guide</a> first.</p></div></header>""" +
        """<main class="ac-body"><section class="ac-card"><acme-product product-id="7"></acme-product></section>""" +
        """<section class="ac-steps"><h2>How it works</h2><ol class="ac-step-list"><li class="ac-step"><strong class="ac-step-title">Pick</strong>""" +
        """<span class="ac-step-text">Choose a product.</span></li><li class="ac-step"><b>Order</b> <i>online</i></li></ol></section>""" +
        """<div class="ac-bar"><a class="ac-brand" href="/"><img src="/icon.png" alt="" width="32" height="32"><span>Acme</span></a></div></main>""" +
        """<footer class="ac-footer" role="contentinfo"><nav class="ac-links" aria-label="Services"><small aria-hidden="true">Services</small>""" +
        """<a class="ac-link" href="/help" aria-current="page">Help</a></nav></footer></div>""";

    [Fact]
    public void A_nested_layout_page_keeps_its_elements_and_only_the_web_component_is_a_chip()
    {
        var html = MailMentionHtml.ToMentions(Page, [], layout: true);

        Raws(html).ShouldBe(["""<acme-product product-id="7"></acme-product>"""]);
        Chip().Replace(html, "#").ShouldBe(Page.Replace("""<acme-product product-id="7"></acme-product>""", "#"));
        MailMentionHtml.ToScriban(html, []).ShouldBe(Page);
        MailVisualMode.Allowed(Page, layout: true).ShouldBeTrue();
    }

    [Fact]
    public void Edited_text_comes_back_in_the_same_structure()
    {
        // what TipTap writes back: its own chip markup, the empty paragraph it adds after a last block that is no paragraph, the heading edited
        var tiptap = Chip().Replace(MailMentionHtml.ToMentions(Page, [], layout: true), m => TipTapChip(Raws(m.Value)[0]))
            .Replace("Getting started", "First steps") + "<p></p>";

        MailMentionHtml.ToScriban(tiptap, []).ShouldBe(Page.Replace("Getting started", "First steps"));
    }

    [Fact]
    public void In_the_mail_editor_the_same_page_is_one_chip_as_before()
    {
        var html = MailMentionHtml.ToMentions(Page, []);

        Raws(html).ShouldBe([Page]);
        MailVisualMode.Allowed(Page).ShouldBeTrue();
    }

    [Theory]
    [InlineData("""<div class="a">Text <p>and a block</p></div>""")]
    [InlineData("""<section><h2>Title</h2>loose text</section>""")]
    [InlineData("""<div onclick="alert(1)">x</div>""")]
    [InlineData("""<a href="javascript:alert(1)">x</a>""")]
    [InlineData("""<img src=" java	script:x">""")]
    [InlineData("""<table><tr><td>x</td></tr></table>""")]
    [InlineData("""<pre>code</pre>""")]
    [InlineData("""<form><input name="q"></form>""")]
    [InlineData("""<p style="color:red">x</p>""")]
    public void What_TipTap_would_change_stays_a_chip_inside_a_kept_container(string inner)
    {
        var body = $"""<div class="outer"><h2>Kept</h2>{inner}</div>""";

        var html = MailMentionHtml.ToMentions(body, [], layout: true);

        Raws(html).ShouldBe([inner]);
        html.ShouldStartWith("""<div class="outer"><h2>Kept</h2><span class="mention""");
        MailMentionHtml.ToScriban(html, []).ShouldBe(body);
    }

    [Fact]
    public void A_web_component_next_to_text_keeps_its_container_of_text()
    {
        const string body = """<p class="lead">Track it: <acme-tracking></acme-tracking></p><div class="hint">See <acme-tracking></acme-tracking> above</div>""";

        var html = MailMentionHtml.ToMentions(body, [], layout: true);

        Raws(html).ShouldBe(["<acme-tracking></acme-tracking>", "<acme-tracking></acme-tracking>"]);
        html.ShouldStartWith("""<p class="lead">Track it: <span""");
        MailMentionHtml.ToScriban(html, []).ShouldBe(body);
    }

    [Fact]
    public void Two_equal_spans_side_by_side_stay_two()
    {
        const string body = """<p><span class="tag">New</span><span class="tag">Sale</span></p>""";

        var html = MailMentionHtml.ToMentions(body, [], layout: true);

        html.ShouldBe(body);
        MailMentionHtml.ToScriban(html, []).ShouldBe(body);
    }

    [Fact]
    public void A_page_that_would_be_one_chip_opens_in_the_source()
    {
        MailVisualMode.Allowed("""<div class="page"><h1>Title</h1>loose text</div>""", layout: true).ShouldBeFalse();
        MailVisualMode.Allowed("""<table><tr><td>x</td></tr></table>""", layout: true).ShouldBeFalse();
        // a page that is one web component is still one chip that opens its attributes
        MailVisualMode.Allowed("<acme-product></acme-product>", layout: true).ShouldBeTrue();
    }

    [Fact]
    public void Scriban_logic_in_a_mail_still_becomes_chips()
    {
        const string body = """<div class="box"><p>{{ if user.email }}Hi{{ end }}</p></div>""";

        var html = MailMentionHtml.ToMentions(body, ["user.email"]);

        Raws(html).ShouldBe([body]);
        Raws(MailMentionHtml.ToMentions("<p>{{ if user.email }}Hi{{ end }}</p>", ["user.email"])).ShouldBe(["{{ if user.email }}", "{{ end }}"]);
    }

    private static string TipTapChip(string raw) =>
        $$"""<span class="mention" data-__type="{{MailPlaceholder.MentionType}}" data-type="mention_MailPlaceholder" data-id="x" data-value="x" data-denotation-char="{" data-__data-json="{{WebUtility.HtmlEncode(System.Text.Json.JsonSerializer.Serialize(new { raw }))}}">@x</span>""";

    private static string[] Raws(string html) => [.. MailMentionHtml.Chips(html).Select(c => c.Raw)];

    [GeneratedRegex("""<span class="mention"[^>]*data-__data-json[^>]*><span[^>]*><span[^>]*>[^<]*</span>[^<]*</span></span>""")]
    private static partial Regex Chip();
}
