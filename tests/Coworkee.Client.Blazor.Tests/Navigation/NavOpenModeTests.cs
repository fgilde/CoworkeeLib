using Bunit;
using Coworkee.Client.Blazor.Components;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Client.Blazor.Pages;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Settings;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

/// <summary>The frame page (<see cref="NavFrame"/>) of entries that show a server page or another site in the layout, and the app bar's "Open in a new tab without layout".</summary>
public sealed class NavOpenModeTests : ClientTestBase
{
    private static readonly Guid Team = Guid.CreateVersion7();

    public NavOpenModeTests()
    {
        Services.AddSingleton<INavigationContributor>(new LayoutCustomizationTests.StaticNavigation(
            new CoworkeeNavItem("Users", "/admin/users", Icons.Material.Outlined.Person, Group: "Admin"),
            new CoworkeeNavItem("Reference", "/api-docs?reference", Icons.Material.Outlined.MenuBook, ForceLoad: true, Group: "Admin")));
        Api.GetSetupStatusAsync(Arg.Any<CancellationToken>()).Returns(new SetupStatusDto(true));
        Api.GetMyGroupLineageAsync(Arg.Any<CancellationToken>()).Returns([]);
        AddAuthorization().SetAuthorized("Ada");
    }

    private Task SetSettingAsync(params NavItemSetting[] rows) => SetSettingsAsync(null, rows);

    private async Task SetSettingsAsync(string? header, params NavItemSetting[] rows)
    {
        Api.GetClientSettingsAsync(Arg.Any<CancellationToken>())
            .Returns(new Dictionary<string, string?> { [NavigationSettings.Items] = NavigationItems.Serialize(rows), [HeaderSettings.Items] = header });
        await Services.GetRequiredService<Theming.ThemeService>().LoadAsync();
    }

    // the token of the newest watch of the frame: its reports count, older ones are ignored
    private int WatchToken() => (int)JSInterop.Invocations["watch"].Last().Arguments[3]!;

    private IRenderedComponent<NavFrame> RenderFrame(string key)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(NavigationItems.FrameHref(key));
        var page = Render<NavFrame>();
        page.WaitForAssertion(() => page.FindAll(".mud-progress-linear").ShouldBeEmpty());
        return page;
    }

    // a footer link to another site in the layout: the frame page takes it only from the footer links the user sees, never an address from the key alone
    [Fact]
    public void A_footer_link_to_another_site_shows_in_the_frame_page()
    {
        Services.AddSingleton<IFooterContributor>(new FooterTests.Links(
            new FooterLink("Status", "https://status.example.com", 1, NavOpenMode.InLayout),
            new FooterLink("Docs", "https://docs.example.com", 2)));

        var page = RenderFrame(FooterLink.FrameKey("https://status.example.com"));

        page.Find("[data-testid='nav-frame']").GetAttribute("src").ShouldBe("https://status.example.com");
        page.Find("[data-testid='page-header']").TextContent.ShouldContain("Status");
        foreach (var key in new[] { "https://docs.example.com", "https://evil.example.com" })
        {
            var other = RenderFrame(FooterLink.FrameKey(key));
            other.FindAll("[data-testid='nav-frame']").ShouldBeEmpty();
        }
    }

    [Fact]
    public async Task Another_site_shows_in_a_sandboxed_frame_by_the_entry_key()
    {
        await SetSettingAsync(new NavItemSetting("link:1", "Admin", "Grafana", Href: "https://grafana.example.com/d/1", OpenMode: NavOpenMode.InLayout));

        var page = RenderFrame("link:1");

        var frame = page.Find("[data-testid='nav-frame']");
        frame.GetAttribute("src").ShouldBe("https://grafana.example.com/d/1");
        frame.GetAttribute("sandbox").ShouldBe("allow-scripts allow-same-origin allow-popups allow-forms");
        frame.GetAttribute("referrerpolicy").ShouldBe("no-referrer");
        page.Find("[data-testid='page-header']").TextContent.ShouldContain("Grafana");
        page.Find("[data-testid='nav-frame-new-tab']").GetAttribute("href").ShouldBe("https://grafana.example.com/d/1");
    }

    [Fact]
    public async Task A_server_page_of_the_app_shows_in_a_frame_without_sandbox()
    {
        await SetSettingAsync();

        var page = RenderFrame("/api-docs?reference");

        var frame = page.Find("[data-testid='nav-frame']");
        frame.GetAttribute("src").ShouldBe("/api-docs?reference");
        frame.HasAttribute("sandbox").ShouldBeFalse();
    }

    // own links stay sandboxed even on this app's origin; only contributed pages of the app's server run without
    [Fact]
    public async Task An_own_link_to_a_server_page_of_the_app_keeps_the_sandbox()
    {
        await SetSettingAsync(new NavItemSetting("link:1", "Admin", "Jobs", Href: "http://localhost/hangfire", OpenMode: NavOpenMode.InLayout));

        var frame = RenderFrame("link:1").Find("[data-testid='nav-frame']");

        frame.GetAttribute("sandbox").ShouldBe("allow-scripts allow-same-origin allow-popups allow-forms");
        // the same origin: no need to hide where it came from
        frame.HasAttribute("referrerpolicy").ShouldBeFalse();
    }

    [Fact]
    public async Task An_own_item_of_the_app_bar_shows_in_the_frame_by_its_key_and_only_for_whom_it_is()
    {
        await SetSettingsAsync($$$"""
            [{"id":"link:1","placement":"Bar","link":{"title":"Grafana","icon":"x","href":"https://grafana.example.com/d","openMode":"InLayout"}},
             {"id":"link:2","placement":"Bar","groups":["{{{Team}}}"],"link":{"title":"Team","icon":"x","href":"https://team.example.com","openMode":"InLayout"}},
             {"id":"link:3","placement":"Bar","link":{"title":"Status","icon":"x","href":"https://status.example.com"}}]
            """);

        var page = RenderFrame("header:link:1");
        page.Find("[data-testid='nav-frame']").GetAttribute("src").ShouldBe("https://grafana.example.com/d");
        page.Find("[data-testid='page-header']").TextContent.ShouldContain("Grafana");

        // not in the user's groups, or opening in a new tab: nothing
        foreach (var key in new[] { "header:link:2", "header:link:3", "header:link:9", "link:1" })
        {
            RenderFrame(key).Find("[data-testid='nav-frame-missing']");
        }
    }

    // the policy of a page is fixed when the app loads: a frame it blocks (or one that never loads) offers a reload and a new tab
    [Fact]
    public async Task A_blocked_frame_offers_to_reload_the_app_or_open_it_in_a_new_tab()
    {
        await SetSettingAsync(new NavItemSetting("link:1", "Admin", "Grafana", Href: "https://grafana.example.com/d", OpenMode: NavOpenMode.InLayout));
        var page = RenderFrame("link:1");
        page.FindAll("[data-testid='nav-frame-blocked']").ShouldBeEmpty();
        // watched by the origin of the framed page
        page.WaitForAssertion(() => JSInterop.Invocations["watch"].Single().Arguments[1].ShouldBe("https://grafana.example.com"));

        await page.InvokeAsync(() => page.Instance.OnBlocked("policy", WatchToken()));

        page.Find("[data-testid='nav-frame-blocked-new-tab']").GetAttribute("href").ShouldBe("https://grafana.example.com/d");
        var nav = Services.GetRequiredService<Bunit.TestDoubles.BunitNavigationManager>();
        await page.Find("[data-testid='nav-frame-reload']").ClickAsync(new());
        nav.History.First().Options.ForceLoad.ShouldBeTrue();
    }

    // the hint is about the frame it was raised for: the next entry starts without it, and a late answer for the frame before is ignored
    [Fact]
    public async Task The_blocked_hint_goes_when_another_entry_opens()
    {
        await SetSettingAsync(
            new NavItemSetting("link:1", "Admin", "Grafana", Href: "https://grafana.example.com/d", OpenMode: NavOpenMode.InLayout),
            new NavItemSetting("link:2", "Admin", "Status", Href: "https://status.example.com", OpenMode: NavOpenMode.InLayout));
        var page = RenderFrame("link:1");
        page.WaitForAssertion(() => JSInterop.Invocations["watch"].Single().Arguments[1].ShouldBe("https://grafana.example.com"));
        await page.InvokeAsync(() => page.Instance.OnBlocked("policy", WatchToken()));
        page.Find("[data-testid='nav-frame-blocked']");
        var first = WatchToken();

        await page.InvokeAsync(() => Services.GetRequiredService<NavigationManager>().NavigateTo(NavigationItems.FrameHref("link:2")));
        page.Render();

        page.WaitForAssertion(() => page.Find("[data-testid='nav-frame']").GetAttribute("src").ShouldBe("https://status.example.com"));
        page.FindAll("[data-testid='nav-frame-blocked']").ShouldBeEmpty();
        page.WaitForAssertion(() => JSInterop.Invocations["watch"].Count.ShouldBe(2));
        // a late report of the first watch: its frame is gone
        await page.InvokeAsync(() => page.Instance.OnBlocked("timeout", first));
        page.FindAll("[data-testid='nav-frame-blocked']").ShouldBeEmpty();
        await page.InvokeAsync(() => page.Instance.OnBlocked("timeout", WatchToken()));
        page.Find("[data-testid='nav-frame-blocked']");
    }

    [Fact]
    public async Task An_entry_the_user_may_not_see_an_unknown_key_or_one_for_a_new_tab_shows_nothing()
    {
        await SetSettingAsync(
            new NavItemSetting("link:1", "Admin", "Grafana", Groups: [Team], Href: "https://grafana.example.com", OpenMode: NavOpenMode.InLayout),
            new NavItemSetting("link:2", "Admin", "Status", Href: "https://status.example.com"),
            new NavItemSetting("/api-docs?reference", "Admin", OpenMode: NavOpenMode.Standalone));

        foreach (var key in new[] { "link:1", "link:2", "/api-docs?reference", "/admin/users", "https://evil.example.com" })
        {
            var page = RenderFrame(key);
            page.FindAll("[data-testid='nav-frame']").ShouldBeEmpty(key);
            page.Find("[data-testid='nav-frame-missing']");
        }
    }

    [Fact]
    public async Task The_frame_follows_a_change_of_the_navigation()
    {
        await SetSettingAsync(new NavItemSetting("link:1", "Admin", "Grafana", Href: "https://grafana.example.com", OpenMode: NavOpenMode.InLayout));
        var page = RenderFrame("link:1");
        page.Find("[data-testid='nav-frame']");

        // the administrator lets it open in a new tab
        await SetSettingAsync(new NavItemSetting("link:1", "Admin", "Grafana", Href: "https://grafana.example.com", OpenMode: NavOpenMode.Standalone));

        page.WaitForAssertion(() => page.Find("[data-testid='nav-frame-missing']"));
    }

    [Fact]
    public async Task The_app_bar_opens_the_current_page_in_a_new_tab_without_layout()
    {
        await SetSettingAsync();
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/admin/users?tab=2");
        var open = JSInterop.SetupVoid("open", "http://localhost/admin/users?tab=2&embed=1", "_blank", "noopener,noreferrer");
        var layout = Render<CoworkeeLayout>(p => p.Add(l => l.Body, (RenderFragment)(b => b.AddContent(0, "body"))));

        layout.WaitForAssertion(() => layout.Find("[data-testid='standalone-button']"));
        await layout.Find("[data-testid='standalone-button']").ClickAsync(new());
        open.VerifyInvoke("open");
    }

    // on the frame page the framed page itself opens in the new tab, as it is
    [Fact]
    public async Task On_the_frame_page_the_app_bar_opens_the_framed_page()
    {
        await SetSettingAsync(new NavItemSetting("link:1", "Admin", "Grafana", Href: "https://grafana.example.com/d", OpenMode: NavOpenMode.InLayout));
        Services.GetRequiredService<NavigationManager>().NavigateTo(NavigationItems.FrameHref("link:1"));
        var open = JSInterop.SetupVoid("open", "https://grafana.example.com/d", "_blank", "noopener,noreferrer");
        var layout = Render<CoworkeeLayout>(p => p.Add(l => l.Body, (RenderFragment)(b => b.AddContent(0, "body"))));

        layout.WaitForAssertion(() => layout.Find("[data-testid='standalone-button']"));
        await layout.Find("[data-testid='standalone-button']").ClickAsync(new());
        open.VerifyInvoke("open");
    }

    [Fact]
    public async Task A_page_without_layout_has_no_button_to_open_it_without_layout()
    {
        await SetSettingAsync();
        Services.GetRequiredService<NavigationManager>().NavigateTo("/admin/users?embed=1");

        var bare = Render<CoworkeeLayout>(p => p.Add(l => l.Body, (RenderFragment)(b => b.AddContent(0, "body"))));

        bare.WaitForAssertion(() => bare.Markup.ShouldContain("body"));
        bare.FindAll("[data-testid='standalone-button']").ShouldBeEmpty();
    }
}
