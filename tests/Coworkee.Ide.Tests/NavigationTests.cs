using System.Runtime.CompilerServices;
using Bunit;
using Coworkee.Ide.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Ide.Tests;

/// <summary>The navigation stays reachable in a narrow tool window: the rail from 600px on, below it a menu on top with the same pages.</summary>
public sealed class NavigationTests : IdeTest
{
    [Theory]
    [InlineData("", "")]
    [InlineData("?x=1", "")]
    [InlineData("entities", "entities")]
    [InlineData("entities/new?module=Sales", "entities")]
    [InlineData("Modules/new", "modules")]
    [InlineData("docs#top", "docs")]
    public void The_current_page_is_the_one_the_rail_marks(string uri, string href) =>
        MainLayout.PageOf(uri)!.Value.Href.ShouldBe(href);

    [Fact]
    public void An_address_outside_the_navigation_has_no_current_page()
    {
        MainLayout.PageOf("nowhere").ShouldBeNull();
        MainLayout.PageOf("entitiesx").ShouldBeNull();
    }

    [Fact]
    public void The_menu_on_top_has_the_pages_of_the_rail_in_their_order_and_names_the_current_one()
    {
        NavigateTo("entities/new?module=Sales");
        var layout = Render();

        // the drawer stays a rail at every width: MudBlazor's temporary drawer below Md (960px) had no button to open it
        var drawer = layout.Find("[data-testid=nav]");
        drawer.ClassList.ShouldContain("mud-drawer-mini");
        drawer.ClassList.ShouldNotContain("mud-drawer-temporary");
        layout.FindAll("[data-testid=nav] .mud-nav-link").Select(l => l.TextContent.Trim()).ShouldBe(MainLayout.Pages.Select(p => p.Text));

        var top = layout.Find("[data-testid=nav-top]");
        top.GetAttribute("aria-label").ShouldBe("Go to page");
        var button = top.QuerySelector("button")!;
        button.TextContent.Trim().ShouldBe("Entities");
        button.GetAttribute("aria-haspopup").ShouldBe("menu");

        button.Click();
        layout.WaitForAssertion(() => layout.FindAll(".mud-menu-item").Select(i => i.TextContent.Trim()).ShouldBe(MainLayout.Pages.Select(p => p.Text)));
        var current = layout.FindAll(".mud-menu-item.ide-current").ShouldHaveSingleItem();
        current.TextContent.Trim().ShouldBe("Entities");
        current.GetAttribute("aria-current").ShouldBe("page");
        layout.FindAll(".mud-menu-item svg").Count.ShouldBe(MainLayout.Pages.Count);
    }

    [Fact]
    public void Choosing_a_page_in_the_menu_opens_it_and_the_menu_follows()
    {
        var layout = Render();
        layout.Find("[data-testid=nav-top] button").TextContent.Trim().ShouldBe("Overview");

        layout.Find("[data-testid=nav-top] button").Click();
        layout.WaitForAssertion(() => layout.FindAll(".mud-menu-item").Count.ShouldBe(MainLayout.Pages.Count));
        layout.FindAll(".mud-menu-item").Single(i => i.TextContent.Trim() == "Texts").Click();

        layout.WaitForAssertion(() => Services.GetRequiredService<NavigationManager>().Uri.ShouldEndWith("/texts"));
        layout.WaitForAssertion(() => layout.Find("[data-testid=nav-top] button").TextContent.Trim().ShouldBe("Texts"));
    }

    [Fact]
    public void The_stylesheet_switches_rail_and_menu_at_600px_without_a_render()
    {
        var css = File.ReadAllText(Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Here())!, "..", "..", "src", "Coworkee.Ide", "wwwroot", "ide.css")));
        var narrow = css[css.IndexOf("@media (max-width: 599.98px)", StringComparison.Ordinal)..];
        narrow = narrow[..narrow.IndexOf("\n}", StringComparison.Ordinal)];

        css.ShouldContain(".ide-topnav { display: none;");
        narrow.ShouldContain(".ide-drawer { display: none !important; }");
        narrow.ShouldContain(".ide-main { margin-left: 0 !important; }");
        narrow.ShouldContain(".ide-topnav { display: flex; }");
    }

    private IRenderedComponent<IComponent> Render() => Render(builder =>
    {
        builder.OpenComponent<MainLayout>(0);
        builder.AddComponentParameter(1, nameof(MainLayout.Body), (RenderFragment)(b => b.AddMarkupContent(0, "<h1>Page</h1>")));
        builder.CloseComponent();
    });

    private static string Here([CallerFilePath] string path = "") => path;
}
