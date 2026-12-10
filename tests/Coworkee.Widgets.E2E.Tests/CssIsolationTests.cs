using static Microsoft.Playwright.Assertions;

namespace Coworkee.Widgets.E2E.Tests;

/// <summary>
/// The CSS of the widgets and of the page stay apart (the spike's <c>harness/css-check.mjs</c>): computed styles of host elements with the loader off
/// and on, and of widget elements on a plain and on a hostile page.
/// </summary>
public sealed class CssIsolationTests(E2EHost fixture)
{
    private static readonly string[] Properties =
    [
        "font-family", "font-size", "font-weight", "color", "background-color", "padding-top", "padding-left", "margin-top", "margin-left",
        "border-top-width", "border-top-style", "line-height", "letter-spacing", "display", "list-style-type", "text-transform", "box-sizing",
        "text-decoration-line", "border-radius",
    ];

    // every element below the roots, with the values of Properties
    private const string Snapshot = """
        ([selector, props]) => [...document.querySelectorAll(selector)]
          .flatMap(root => [...root.querySelectorAll('*')])
          .filter(e => !['STYLE', 'LINK', 'SCRIPT'].includes(e.tagName))
          .map(e => { const cs = getComputedStyle(e); return { tag: e.tagName.toLowerCase() + (typeof e.className === 'string' && e.className ? '.' + e.className.split(' ')[0] : ''), values: props.map(p => cs.getPropertyValue(p)) }; })
        """;

    private const string Widgets = "#picker, #list-g, #list-h, #dense";

    private async Task<Element[]> SnapshotAsync(string url, string selector)
    {
        await using var host = await fixture.OpenAsync(url);
        if (!url.Contains("widgets=0", StringComparison.Ordinal))
        {
            await host.ReadyAsync();
            await Expect(host.Page.Locator("#table tr.cw-data-table__row")).ToHaveCountAsync(4);
        }

        await host.Page.WaitForTimeoutAsync(800); // fonts and transitions settle
        var elements = await host.Page.EvaluateAsync<System.Text.Json.JsonElement>(Snapshot, new object[] { selector, Properties });
        return [.. elements.EnumerateArray().Select(e => new Element(e.GetProperty("tag").GetString()!, [.. e.GetProperty("values").EnumerateArray().Select(v => v.GetString()!)]))];
    }

    private static List<string> Differences(Element[] before, Element[] after, Func<string, string, bool>? ignore = null)
    {
        before.Length.ShouldBe(after.Length);
        return [.. before.Zip(after).SelectMany(pair => Properties.Select((property, i) => (property, i))
            .Where(p => pair.First.Values[p.i] != pair.Second.Values[p.i] && ignore?.Invoke(pair.First.Tag, p.property) != true)
            .Select(p => $"{pair.First.Tag} {p.property}: {pair.First.Values[p.i]} -> {pair.Second.Values[p.i]}"))];
    }

    [Fact]
    public async Task Customer_variables_reach_the_widgets()
    {
        fixture.RequireApp();
        await using var host = await fixture.OpenAsync(fixture.Site("host.html"));
        await host.ReadyAsync();

        // .themed { --cw-primary: rgb(1, 2, 3) } on the element: the widget's primary button takes it, the others keep the theme's
        var themed = host.Page.Locator("#themed .cw-sample-list__menu button");
        await Expect(themed).ToBeVisibleAsync();
        (await themed.EvaluateAsync<string>("b => getComputedStyle(b).backgroundColor")).ShouldBe("rgb(1, 2, 3)");
        (await host.Page.Locator("#list-g .cw-sample-list__menu button").EvaluateAsync<string>("b => getComputedStyle(b).backgroundColor")).ShouldNotBe("rgb(1, 2, 3)");
    }

    [Theory]
    [InlineData("host.html")]
    [InlineData("hostile.html")]
    public async Task Widgets_do_not_change_the_host(string page)
    {
        fixture.RequireApp();

        var off = await SnapshotAsync(fixture.Site(page + "?widgets=0"), "#host");
        var on = await SnapshotAsync(fixture.Site(page), "#host");

        off.Length.ShouldBe(25);
        Differences(off, on).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_hostile_page_does_not_change_the_widgets()
    {
        fixture.RequireApp();

        var plain = await SnapshotAsync(fixture.Site("host.html"), Widgets);
        var hostile = await SnapshotAsync(fixture.Site("hostile.html"), Widgets);

        plain.Length.ShouldBeGreaterThan(50);
        // the guard leaves SVG alone (revert would break the icons), so `* { font-size }` of the page reaches the paths of an icon, as in the spike
        Differences(plain, hostile, (tag, property) => tag == "path" && property == "font-size").ShouldBeEmpty();
        Differences(plain, hostile).ShouldContain(d => d.StartsWith("path font-size: ", StringComparison.Ordinal)); // the hostile rules were there
    }

    public sealed record Element(string Tag, string[] Values);
}
