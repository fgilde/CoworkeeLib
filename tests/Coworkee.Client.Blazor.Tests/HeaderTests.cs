using Bunit;
using Coworkee.Client.Blazor.Components;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Client.Blazor.Security;
using Coworkee.Client.Blazor.Theming;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Settings;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

/// <summary>The managed header: the administrator's order, placement and hidden items of the app bar (setting <see cref="HeaderSettings.Items"/>).</summary>
public sealed class HeaderTests : ClientTestBase
{
    public HeaderTests()
    {
        Api.GetSetupStatusAsync(Arg.Any<CancellationToken>()).Returns(new SetupStatusDto(true));
        Services.AddSingleton<IAppBarContributor>(new Bar());
        AddAuthorization().SetAuthorized("Ada");
    }

    private void Configure(string? json, string? position = null, string? second = null) =>
        Api.GetClientSettingsAsync(default).ReturnsForAnyArgs(new Dictionary<string, string?>
        {
            [HeaderSettings.Items] = json, [HeaderSettings.Position] = position, [HeaderSettings.SecondPosition] = second,
        });

    private IRenderedComponent<CoworkeeLayout> RenderLayout() =>
        Render<CoworkeeLayout>(p => p.Add(l => l.Body, (RenderFragment)(b => b.AddContent(0, "body"))));

    private static HeaderItem Item(string id, int order) => new(id, id, string.Empty, order);

    [Fact]
    public void App_bar_items_carry_guide_anchors()
    {
        Configure(null);

        var layout = RenderLayout();

        layout.WaitForAssertion(() => layout.FindAll("[data-guide^='appbar:']").Select(e => e.GetAttribute("data-guide")).ShouldContain($"appbar:{HeaderItems.Search}"));
    }

    [Fact]
    public void The_configured_order_wins_and_new_items_join_after_their_default_neighbour()
    {
        HeaderItem[] available = [Item("a", 1), Item("b", 2), Item("new", 3), Item("c", 4)];
        HeaderItemSetting[] configured = [new("c", HeaderPlacement.Bar), new("gone", HeaderPlacement.Bar), new("b", HeaderPlacement.Hidden), new("a", HeaderPlacement.Overflow)];

        var arranged = HeaderItems.Arrange(available, configured);

        arranged.Select(i => i.Item.Id).ShouldBe(["c", "b", "new", "a"]);
        arranged.Select(i => i.Placement).ShouldBe([HeaderPlacement.Bar, HeaderPlacement.Hidden, HeaderPlacement.Bar, HeaderPlacement.Overflow]);
        // without a configuration the default order
        HeaderItems.Arrange(available, []).Select(i => i.Item.Id).ShouldBe(["a", "b", "new", "c"]);
    }

    [Fact]
    public void The_account_menu_cannot_be_hidden_and_broken_settings_fall_back_to_the_defaults()
    {
        HeaderItems.Arrange([Item(HeaderItems.User, 1)], HeaderItems.Parse("""[{"id":"user","placement":"Hidden"}]""")).Single().Placement.ShouldBe(HeaderPlacement.Bar);
        HeaderItems.Parse("not json").ShouldBeEmpty();
        HeaderItems.Parse(null).ShouldBeEmpty();
        var settings = new[] { new HeaderItemSetting("about", HeaderPlacement.Overflow) };
        HeaderItems.Parse(HeaderItems.Serialize(settings)).ShouldBe(settings);
    }

    [Fact]
    public void Permissions_and_their_match_round_trip_and_are_left_out_when_there_are_none()
    {
        var parsed = HeaderItems.Parse("""[{"id":"about","placement":"Overflow","permissions":["A","B"],"match":"All"},{"id":"rtl","placement":"Bar"}]""");

        parsed[0].Permissions.ShouldBe(["A", "B"]);
        parsed[0].Match.ShouldBe(PermissionMatch.All);
        // settings saved before items could be restricted have no restriction
        parsed[1].Permissions.ShouldBeNull();
        parsed[1].Match.ShouldBe(PermissionMatch.Any);
        var json = HeaderItems.Serialize(parsed);
        json.ShouldBe("""[{"id":"about","placement":"Overflow","permissions":["A","B"],"match":"All"},{"id":"rtl","placement":"Bar"}]""");
        HeaderItems.Serialize([new HeaderItemSetting("about", HeaderPlacement.Bar, ["A"])]).ShouldBe("""[{"id":"about","placement":"Bar","permissions":["A"]}]""");
    }

    [Fact]
    public async Task Restricted_items_show_only_with_any_or_all_of_their_permissions_and_follow_changes_of_them()
    {
        Api.GetMyPermissionsAsync(default).ReturnsForAnyArgs(["A"], ["A", "B"]);
        Configure("""
            [{"id":"about","placement":"Bar","permissions":["A","B"],"match":"All"},{"id":"rtl","placement":"Bar","permissions":["A","B"]},
             {"id":"user","placement":"Bar","permissions":["X"]}]
            """);

        var layout = RenderLayout();

        layout.WaitForAssertion(() => layout.Find("[data-testid='rtl-toggle']"));
        layout.FindAll("[data-testid='about-button']").ShouldBeEmpty();
        // nobody can be locked out of signing out
        layout.Find("[data-testid='user-menu']");

        await layout.InvokeAsync(Services.GetRequiredService<PermissionStore>().Reset);

        layout.WaitForAssertion(() => layout.Find("[data-testid='about-button']"));
    }

    [Fact]
    public async Task An_item_with_groups_shows_after_the_user_joins_one_of_them()
    {
        var group = Guid.CreateVersion7();
        var lineage = new List<Guid>();
        Api.GetMyGroupLineageAsync(Arg.Any<CancellationToken>()).Returns(_ => lineage.ToArray());
        Configure($$"""[{"id":"about","placement":"Bar","groups":["{{group}}"]},{"id":"rtl","placement":"Bar"}]""");

        var layout = RenderLayout();

        layout.WaitForAssertion(() => layout.Find("[data-testid='rtl-toggle']"));
        await Task.Delay(100);
        layout.FindAll("[data-testid='about-button']").ShouldBeEmpty();

        // an administrator adds the user to the group: the realtime signal reloads the lineage
        lineage.Add(group);
        Services.GetRequiredService<FakeRealtimeConnection>().Push(Coworkee.Contracts.Realtime.RealtimeTopics.TenantPermissions);

        layout.WaitForAssertion(() => layout.Find("[data-testid='about-button']"), TimeSpan.FromSeconds(5));
    }

    [Fact]
    public void App_items_get_an_id_from_their_component_unless_they_name_one()
    {
        new AppBarItem(typeof(LayoutCustomizationTests.LanguageSwitch)).Id.ShouldBe(nameof(LayoutCustomizationTests.LanguageSwitch));
        new AppBarItem(typeof(LayoutCustomizationTests.LanguageSwitch), Id: "groups", Title: "Groups").Title.ShouldBe("Groups");
    }

    [Fact]
    public void The_app_bar_follows_the_configured_order_and_hides_items()
    {
        Configure("""[{"id":"about","placement":"Bar"},{"id":"search","placement":"Bar"},{"id":"rtl","placement":"Hidden"}]""");

        var layout = RenderLayout();

        layout.WaitForAssertion(() => layout.FindAll("[data-testid='rtl-toggle']").ShouldBeEmpty());
        var bar = layout.Find(".mud-appbar").InnerHtml;
        bar.IndexOf("about-button", StringComparison.Ordinal).ShouldBeLessThan(bar.IndexOf("palette-button", StringComparison.Ordinal));
        // the app's item is not configured: it keeps its default place after the search
        bar.IndexOf("palette-button", StringComparison.Ordinal).ShouldBeLessThan(bar.IndexOf("language-switch", StringComparison.Ordinal));
        layout.FindAll("[data-testid='app-bar-more']").ShouldBeEmpty();
    }

    [Fact]
    public async Task Items_in_the_overflow_menu_show_there_and_the_search_keeps_its_shortcut()
    {
        Configure("""[{"id":"about","placement":"Overflow"},{"id":"search","placement":"Overflow"}]""");

        var layout = RenderLayout();

        layout.WaitForAssertion(() => layout.Find("[data-testid='app-bar-more']"));
        layout.FindAll("[data-testid='about-button']").ShouldBeEmpty();
        layout.FindAll("[data-testid='palette-button']").ShouldBeEmpty();
        await layout.Find("[data-testid='app-bar-more'] button").ClickAsync(new());
        layout.WaitForAssertion(() => layout.Find("[data-testid='about-button']"));
        await layout.Find("[data-testid='header-search']").ClickAsync(new());
        layout.WaitForAssertion(() => layout.Find("[data-testid='palette']"));
    }

    [Fact]
    public async Task The_role_switch_is_an_item_of_its_own_that_can_move_to_the_overflow_menu_or_be_hidden()
    {
        MyRoleDto[] roles = [new(Guid.NewGuid(), "Sales", null, true), new(Guid.NewGuid(), "Support", null, true)];
        Api.GetMyRolesAsync(null, Arg.Any<CancellationToken>()).Returns(new MyRolesDto(true, null, roles));
        Configure(null);
        var layout = RenderLayout();
        // by default in the bar, before the account menu and no longer inside it
        layout.WaitForAssertion(() => layout.Find("[data-testid='active-role']"));
        var bar = layout.Find(".mud-appbar").InnerHtml;
        bar.IndexOf("active-role", StringComparison.Ordinal).ShouldBeLessThan(bar.IndexOf("user-menu", StringComparison.Ordinal));

        Configure("""[{"id":"role","placement":"Overflow"}]""");
        await layout.InvokeAsync(Services.GetRequiredService<ThemeService>().LoadAsync);
        layout.WaitForAssertion(() => layout.FindAll(".mud-appbar [data-testid='active-role']").ShouldBeEmpty());
        await layout.Find("[data-testid='app-bar-more'] button").ClickAsync(new());
        layout.WaitForAssertion(() => layout.Find("[data-testid='active-role-menu']"));

        Configure("""[{"id":"role","placement":"Hidden"}]""");
        await layout.InvokeAsync(Services.GetRequiredService<ThemeService>().LoadAsync);
        layout.WaitForAssertion(() => layout.FindAll("[data-testid='active-role-menu']").ShouldBeEmpty());
        layout.Find("[data-testid='user-menu']");
    }

    [Fact]
    public async Task A_saved_header_reaches_the_open_app_bar()
    {
        Configure(null);
        var layout = RenderLayout();
        layout.WaitForAssertion(() => layout.Find("[data-testid='rtl-toggle']"));

        Configure("""[{"id":"rtl","placement":"Hidden"}]""");
        await layout.InvokeAsync(Services.GetRequiredService<ThemeService>().LoadAsync);

        layout.WaitForAssertion(() => layout.FindAll("[data-testid='rtl-toggle']").ShouldBeEmpty());
    }

    [Fact]
    public void A_second_bar_shows_the_items_placed_there_at_its_own_edge_with_its_own_overflow_menu()
    {
        Configure("""[{"id":"about","placement":"SecondBar"},{"id":"rtl","placement":"SecondOverflow"},{"id":"user","placement":"SecondBar"}]""", "Top", "Right");

        var layout = RenderLayout();

        layout.WaitForAssertion(() => layout.Find("[data-testid='app-bar-2']").GetAttribute("data-position").ShouldBe("Right"));
        var second = layout.Find("[data-testid='app-bar-2']");
        second.QuerySelector("[data-testid='about-button']").ShouldNotBeNull();
        second.QuerySelector("[data-testid='user-menu']").ShouldNotBeNull();
        second.QuerySelector("[data-testid='app-bar-more-2']").ShouldNotBeNull();
        var first = layout.Find("[data-testid='app-bar']");
        first.QuerySelector("[data-testid='about-button']").ShouldBeNull();
        first.QuerySelector("[data-testid='user-menu']").ShouldBeNull();
        first.QuerySelector("[data-testid='app-bar-menu']").ShouldNotBeNull();
        layout.Find(".mud-layout").ClassList.ShouldContain("cw-bar-right");
    }

    [Fact]
    public void Without_a_second_bar_its_items_stay_in_the_first_one()
    {
        Configure("""[{"id":"about","placement":"SecondBar"},{"id":"user","placement":"SecondBar"}]""");

        var layout = RenderLayout();

        layout.WaitForAssertion(() => layout.Find("[data-testid='app-bar'] [data-testid='about-button']"));
        layout.Find("[data-testid='app-bar'] [data-testid='user-menu']");
        layout.FindAll("[data-testid='app-bar-2']").ShouldBeEmpty();
    }

    [Fact]
    public void A_bar_at_the_right_edge_alone_leaves_the_menu_button_and_the_name_to_the_navigation()
    {
        Configure(null, "Right");

        var layout = RenderLayout();

        layout.WaitForAssertion(() => layout.Find("[data-testid='app-bar']").TagName.ShouldBe("NAV"));
        layout.Find("[data-testid='app-bar']").GetAttribute("data-position").ShouldBe("Right");
        layout.FindAll(".mud-appbar").ShouldBeEmpty();
        layout.Find("[data-testid='drawer-head'] [data-testid='drawer-toggle']");
        layout.Find(".mud-layout").ClassList.ShouldContain("cw-no-top-bar");
        layout.Find(".mud-drawer").ClassList.ShouldContain("mud-drawer-clipped-never");
    }

    [Theory]
    [InlineData("Top", null, true)]
    [InlineData("Right", null, false)]
    [InlineData("Left", null, false)]
    [InlineData("Bottom", null, false)]
    [InlineData("Right", "Top", true)]
    public void Sticky_bars_stick_below_a_top_bar_and_at_the_very_top_without_one(string position, string? second, bool topBar)
    {
        Configure(null, position, second);

        var layout = RenderLayout();

        layout.WaitForAssertion(() => layout.Find("[data-testid='app-bar']"));
        layout.Find(".mud-layout").ClassList.Contains("cw-no-top-bar").ShouldBe(!topBar);
        // the line every sticky bar uses: app bar plus notch with a top bar, the notch alone without one
        var css = Layout.HeaderStyles.Css;
        css.ShouldContain(":root { --cw-sticky-top: calc(var(--mud-appbar-height) + env(safe-area-inset-top, 0px)); }");
        css.ShouldContain(".cw-no-top-bar { --cw-edge-top: 0px; --cw-sticky-top: env(safe-area-inset-top, 0px); }");
    }

    [Fact]
    public void The_sticky_tabs_the_form_toolbars_and_the_facets_follow_the_sticky_line()
    {
        Components.SettingsFormRules.FormAttributes[nameof(MudBlazor.Extensions.Components.ObjectEdit.MudExObjectEditForm<object>.StickyToolbarTop)]
            .ShouldBe("var(--cw-sticky-top, var(--mud-appbar-height))");
        var tabs = Render<Components.StickyMergeTabs>().Find("style").TextContent;
        tabs.ShouldContain("top: var(--cw-sticky-top, var(--mud-appbar-height))");
        tabs.ShouldNotContain("top: var(--mud-appbar-height)");
    }

    [Fact]
    public void The_sign_in_button_keeps_one_line_in_a_narrow_bar()
    {
        // checked in Chromium at 390 px: the button shrank to its longest word and broke "Sign in" into two lines; the app name truncates instead
        AddAuthorization().SetNotAuthorized();

        var menu = Render<CoworkeeUserMenu>();

        menu.Find("[data-testid='sign-in']").ClassList.ShouldContain("cw-sign-in");
        Layout.HeaderStyles.Css.ShouldContain(".mud-appbar .cw-sign-in { flex-shrink: 0; white-space: nowrap; }");
    }

    [Theory]
    [InlineData("Right", MudBlazor.Placement.Start)]
    [InlineData("Left", MudBlazor.Placement.End)]
    [InlineData(null, MudBlazor.Placement.Bottom)]
    [InlineData("Bottom", MudBlazor.Placement.Bottom)]
    public void The_tooltips_of_a_bar_at_the_side_open_beside_the_icon_away_from_the_edge(string? position, MudBlazor.Placement expected)
    {
        // checked in Chromium: below an icon at the right edge a long tooltip was cut by the window, wrapped narrower, centred again and slid for frames
        Configure("""[{"id":"search","placement":"Bar"},{"id":"rtl","placement":"Bar"},{"id":"link:1","placement":"Bar","link":{"title":"Docs","icon":"x","href":"/d"}}]""", position);

        var layout = RenderLayout();

        layout.WaitForAssertion(() => layout.Find("a[data-link='link:1']"));
        string[] items = ["Search (Ctrl+K)", "Right to left", "Docs"];
        var tooltips = layout.FindComponents<MudBlazor.MudTooltip>().Select(t => (t.Instance.Text, t.Instance.Placement)).ToList();
        tooltips.Where(t => items.Contains(t.Text)).ShouldBe(items.Select(i => (i, expected)), ignoreOrder: true, customMessage: string.Join(", ", tooltips));
        // outside a bar the tooltips keep MudBlazor's place
        new MudBlazor.MudTooltip().Placement.ShouldBe(HeaderMenuOrigins.Default.Tooltip);
    }

    [Fact]
    public void A_bar_at_the_left_or_right_edge_never_scrolls_sideways()
    {
        // checked in Chromium: overflow-y alone turned overflow-x to auto, and the account button's ml-2 (!important) pushed it 8 px past the edge
        var css = Layout.HeaderStyles.Css;
        css.ShouldContain("overflow-y: auto; overflow-x: hidden;");
        css.ShouldContain(".cw-side-bar .mud-button-root:not(.mud-icon-button) { min-width: 0; padding: 4px; margin: 0 !important; }");
    }

    [Theory]
    [InlineData("Top", "Bar")]
    [InlineData("Right", "Bar")]
    [InlineData("Left", "Overflow")]
    [InlineData("Top", "SecondBar")]
    public async Task The_palette_opens_outside_every_bar_so_its_backdrop_cannot_cover_it(string position, string placement)
    {
        // a bar is fixed with a z-index: a palette inside it lay under its own backdrop (and under other bars)
        Configure($$"""[{"id":"search","placement":"{{placement}}"}]""", position, placement == "SecondBar" ? "Right" : null);
        var layout = RenderLayout();
        layout.WaitForAssertion(() => layout.Find("[data-testid='app-bar']"));

        if (placement == "Overflow")
        {
            await layout.Find("[data-testid='app-bar-more'] button").ClickAsync(new());
            await layout.Find("[data-testid='header-search']").ClickAsync(new());
        }
        else
        {
            await layout.Find("[data-testid='palette-button']").ClickAsync(new());
        }

        layout.WaitForAssertion(() => layout.Find("[data-testid='palette']"));
        layout.FindAll("[data-testid='palette']").Count.ShouldBe(1);
        layout.FindAll("[data-testid^='app-bar'] [data-testid='palette'], [data-testid^='app-bar'] [data-testid='palette-backdrop']").ShouldBeEmpty();
        layout.Find("[data-testid='palette']").ParentElement!.ClassList.ShouldContain("mud-layout");
    }

    [Fact]
    public async Task A_bar_at_the_right_edge_alone_opens_an_unpinned_navigation_with_its_own_menu_button()
    {
        Configure(null, "Right");
        var layout = RenderLayout();
        layout.WaitForAssertion(() => layout.Find("[data-testid='drawer-head'] [data-testid='drawer-toggle']"));
        await layout.Find("[data-testid='drawer-toggle']").ClickAsync(new());
        layout.WaitForAssertion(() => layout.Find("[data-testid='nav-pin'] button, button[data-testid='nav-pin']"));

        // the overlay hides when closed: the button in its head went with it
        await layout.Find("[data-testid='nav-pin'] button, button[data-testid='nav-pin']").ClickAsync(new());

        layout.WaitForAssertion(() => layout.FindAll("[data-testid='drawer-head']").ShouldBeEmpty());
        var menu = layout.Find("[data-testid='app-bar'] [data-testid='app-bar-menu']");
        var open = layout.Find(".mud-drawer").ClassList.Contains("mud-drawer--open");
        await menu.ClickAsync(new());
        layout.WaitForAssertion(() => layout.Find(".mud-drawer").ClassList.Contains("mud-drawer--open").ShouldBe(!open));
    }

    [Fact]
    public async Task The_theme_decides_whether_the_app_name_shows_in_the_app_bar_and_at_the_head_of_the_navigation()
    {
        Services.AddSingleton(new CoworkeeClientOptions { AppTitle = "Demo" });
        Configure(null);
        var layout = RenderLayout();
        layout.WaitForAssertion(() => layout.Find("[data-testid='app-bar']").TextContent.ShouldContain("Demo"));

        await layout.InvokeAsync(() => Services.GetRequiredService<ThemeService>().Preview(new CoworkeeTheme { ShowAppNameInAppBar = false }));
        layout.WaitForAssertion(() => layout.Find("[data-testid='app-bar']").TextContent.ShouldNotContain("Demo"));

        await layout.InvokeAsync(() => Services.GetRequiredService<ThemeService>().Preview(new CoworkeeTheme { ShowAppNameInAppBar = false, NavBesideAppBar = true }));
        await layout.Find("[data-testid='drawer-toggle']").ClickAsync(new());
        layout.WaitForAssertion(() => layout.Find("[data-testid='drawer-head']").TextContent.ShouldContain("Demo"));

        await layout.InvokeAsync(() => Services.GetRequiredService<ThemeService>().Preview(new CoworkeeTheme { NavBesideAppBar = true, ShowAppNameInNav = false }));
        layout.WaitForAssertion(() => layout.Find("[data-testid='drawer-head']").TextContent.ShouldNotContain("Demo"));
    }

    [Fact]
    public async Task A_theme_puts_the_navigation_beside_the_app_bar_with_the_menu_button_in_its_head()
    {
        Configure(null);
        var layout = RenderLayout();
        layout.WaitForAssertion(() => layout.Find("[data-testid='app-bar-menu']"));
        layout.Find(".mud-drawer").ClassList.ShouldContain("mud-drawer-clipped-always");

        await layout.InvokeAsync(() => Services.GetRequiredService<ThemeService>().Preview(new CoworkeeTheme { NavBesideAppBar = true }));

        layout.WaitForAssertion(() => layout.Find("[data-testid='drawer-head'] [data-testid='drawer-toggle']"));
        layout.FindAll("[data-testid='app-bar-menu']").ShouldBeEmpty();
        layout.Find(".mud-drawer").ClassList.ShouldContain("mud-drawer-clipped-never");
    }

    [Fact]
    public async Task A_saved_position_moves_the_open_app_bar()
    {
        Configure(null);
        var layout = RenderLayout();
        layout.WaitForAssertion(() => layout.Find("[data-testid='app-bar']").GetAttribute("data-position").ShouldBe("Top"));

        Configure(null, "Bottom", "Left");
        await layout.InvokeAsync(Services.GetRequiredService<ThemeService>().LoadAsync);

        layout.WaitForAssertion(() => layout.Find("[data-testid='app-bar']").GetAttribute("data-position").ShouldBe("Bottom"));
        layout.Find("[data-testid='app-bar-2']").GetAttribute("data-position").ShouldBe("Left");
    }

    [Fact]
    public void Spacers_stay_where_the_administrator_put_them_and_a_hidden_one_is_gone()
    {
        HeaderItem[] available = [Item("a", 1), Item("b", 2)];

        var arranged = HeaderItems.Arrange(available,
            [new("a", HeaderPlacement.Bar), new("spacer", HeaderPlacement.Bar), new("b", HeaderPlacement.Bar), new("spacer-2", HeaderPlacement.Hidden)]);

        arranged.Select(i => i.Item.Id).ShouldBe(["a", "spacer", "b"]);
        HeaderItems.Arrange(available, []).ShouldNotContain(i => HeaderItems.IsSpacer(i.Item.Id), "without a configuration the bar keeps its items at the end");
        HeaderItems.NewSpacerId(["spacer", "spacer-2"]).ShouldBe("spacer-3");
    }

    [Fact]
    public async Task A_spacer_splits_the_bar_and_the_menus_open_towards_its_middle()
    {
        Configure("""[{"id":"user","placement":"Bar"},{"id":"spacer","placement":"Bar"},{"id":"about","placement":"Bar"},{"id":"theme","placement":"Overflow"}]""");

        var layout = RenderLayout();

        layout.WaitForAssertion(() => layout.Find("[data-testid='app-bar'] [data-testid='app-bar-spacer']"));
        var bar = layout.Find(".mud-appbar").InnerHtml;
        bar.IndexOf("user-menu", StringComparison.Ordinal).ShouldBeLessThan(bar.IndexOf("app-bar-spacer", StringComparison.Ordinal));
        bar.IndexOf("app-bar-spacer", StringComparison.Ordinal).ShouldBeLessThan(bar.IndexOf("about-button", StringComparison.Ordinal));
        // the account menu sits at the start now: it opens from its left edge, not off the window
        await layout.Find("[data-testid='user-menu'] button").ClickAsync(new());
        layout.WaitForAssertion(() => layout.Find(".mud-popover-open").ClassList.ShouldContain("mud-popover-anchor-bottom-left"));
    }

    [Fact]
    public async Task The_menus_of_a_bar_at_the_bottom_open_upwards()
    {
        Configure("""[{"id":"about","placement":"Overflow"}]""", "Bottom");

        var layout = RenderLayout();

        layout.WaitForAssertion(() => layout.Find("[data-testid='app-bar-more']"));
        await layout.Find("[data-testid='app-bar-more'] button").ClickAsync(new());
        layout.WaitForAssertion(() => layout.Find(".mud-popover-open").ClassList.ShouldContain("mud-popover-anchor-top-right"));
        await layout.Find("[data-testid='user-menu'] button").ClickAsync(new());
        layout.WaitForAssertion(() => layout.FindAll(".mud-popover-open").ShouldAllBe(p => p.ClassList.Contains("mud-popover-anchor-top-right")));
    }

    private static HeaderItemSetting Own(string id, HeaderPlacement placement, string? target = null) =>
        new(id, placement, Link: new HeaderLink("Docs", "icon", target is null ? "/docs" : null, target));

    [Fact]
    public void Link_rows_survive_arrange_only_where_configured()
    {
        HeaderItem[] available = [Item("a", 1), Item("b", 2)];
        HeaderItemSetting[] configured = [new("b", HeaderPlacement.Bar), Own("link:1", HeaderPlacement.Overflow), new("a", HeaderPlacement.Bar), new("link:9", HeaderPlacement.Bar)];

        var arranged = HeaderItems.Arrange(available, configured);

        // the row without a link is no entry; the link keeps its place and carries its data
        arranged.Select(i => i.Item.Id).ShouldBe(["b", "link:1", "a"]);
        arranged[1].Item.Link!.Href.ShouldBe("/docs");
        arranged[1].Placement.ShouldBe(HeaderPlacement.Overflow);
        HeaderItems.Arrange(available, []).Select(i => i.Item.Id).ShouldBe(["a", "b"]);
        HeaderItems.IsOwn("link:1").ShouldBeTrue();
        HeaderItems.IsOwn("report:7").ShouldBeTrue();
        HeaderItems.IsOwn("spacer-2").ShouldBeFalse();
        HeaderItems.Parse(HeaderItems.Serialize(configured.Take(2))).ShouldBe(configured.Take(2));
    }

    [Fact]
    public void Hidden_link_row_is_removed_like_a_spacer()
    {
        var arranged = HeaderItems.Arrange([Item("a", 1)], [Own("link:1", HeaderPlacement.Hidden), Own("report:7", HeaderPlacement.Hidden, "report:7")]);

        arranged.Select(i => i.Item.Id).ShouldBe(["a"]);
    }

    [Fact]
    public async Task Link_item_renders_as_button_with_tooltip()
    {
        Configure("""[{"id":"link:1","placement":"Bar","link":{"title":"Docs","icon":"x","href":"https://e.com/d","newTab":true}}]""");

        var layout = RenderLayout();

        var link = layout.WaitForElement("a[data-link='link:1']");
        link.GetAttribute("href").ShouldBe("https://e.com/d");
        link.GetAttribute("target").ShouldBe("_blank");
        link.GetAttribute("aria-label").ShouldBe("Docs");
        // saved before the open mode: "newTab" is a new tab, with the sign and the note in the tooltip
        layout.Find("[data-header-new-tab='link:1']");
        layout.FindComponents<MudBlazor.MudTooltip>().Select(t => t.Instance.Text).ShouldContain("Docs (Opens in a new tab)");
        await Task.CompletedTask;
    }

    [Fact]
    public void Links_of_the_app_bar_open_by_the_rules_of_the_navigation()
    {
        Configure("""
            [{"id":"link:1","placement":"Bar","link":{"title":"Status","icon":"x","href":"https://status.example.com"}},
             {"id":"link:2","placement":"Bar","link":{"title":"Docs","icon":"x","href":"/docs"}},
             {"id":"link:3","placement":"Bar","link":{"title":"Grafana","icon":"x","href":"https://grafana.example.com/d","openMode":"InLayout"}},
             {"id":"link:4","placement":"Overflow","link":{"title":"Users","icon":"x","href":"/admin/users?tab=2","openMode":"Standalone"}}]
            """);

        var layout = RenderLayout();

        // another site by default in a new tab, a page of the app in the layout
        layout.WaitForElement("a[data-link='link:1']").GetAttribute("target").ShouldBe("_blank");
        layout.Find("a[data-link='link:2']").GetAttribute("href").ShouldBe("/docs");
        layout.Find("a[data-link='link:2']").HasAttribute("target").ShouldBeFalse();
        layout.FindAll("[data-header-new-tab='link:2']").ShouldBeEmpty();
        // another site in the layout goes to the frame page by the item's key
        layout.Find("a[data-link='link:3']").GetAttribute("href").ShouldBe("/view?entry=header%3Alink%3A3");
        layout.Find("a[data-link='link:3']").HasAttribute("target").ShouldBeFalse();
        layout.FindAll("[data-header-new-tab='link:3']").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_page_of_the_app_in_a_new_tab_opens_without_layout_also_from_the_more_menu()
    {
        Configure("""[{"id":"link:4","placement":"Overflow","link":{"title":"Users","icon":"x","href":"/admin/users?tab=2","openMode":"Standalone"}}]""");
        var layout = RenderLayout();

        await layout.WaitForElement("[data-testid='app-bar-more'] button").ClickAsync(new());

        var item = layout.WaitForElement("a[data-link='link:4']");
        item.GetAttribute("href").ShouldBe("/admin/users?tab=2&embed=1");
        item.GetAttribute("target").ShouldBe("_blank");
        layout.Find("[data-header-new-tab='link:4']");
    }

    [Fact]
    public void Legacy_new_tab_of_a_link_reads_as_a_new_tab_and_is_never_written()
    {
        var parsed = HeaderItems.Parse("""[{"id":"link:1","placement":"Bar","link":{"title":"D","icon":"x","href":"/d","newTab":true}},{"id":"link:2","placement":"Bar","link":{"title":"E","icon":"x","href":"/e","newTab":true,"openMode":"InLayout"}}]""");

        parsed.Select(p => p.Link!.OpenMode).ShouldBe([Coworkee.Contracts.Settings.NavOpenMode.Standalone, Coworkee.Contracts.Settings.NavOpenMode.InLayout]);
        var json = HeaderItems.Serialize(parsed);
        json.ShouldNotContain("newTab");
        json.ShouldContain("\"openMode\":\"Standalone\"");
    }

    [Fact]
    public void Report_item_hidden_when_not_openable()
    {
        var provider = Substitute.For<INavigationTargetProvider>();
        provider.Kind.Returns("report");
        provider.OpenableAsync(Arg.Any<IEnumerable<string>>(), Arg.Any<CancellationToken>()).Returns((IReadOnlySet<string>)new HashSet<string> { "1" });
        provider.Href("1").Returns("/reports/1");
        Services.AddSingleton(provider);
        Configure("""
            [{"id":"report:1","placement":"Bar","link":{"title":"One","icon":"x","target":"report:1"}},
             {"id":"report:2","placement":"Bar","link":{"title":"Two","icon":"x","target":"report:2"}}]
            """);

        var layout = RenderLayout();

        layout.WaitForAssertion(() => layout.Find("a[data-link='report:1']").GetAttribute("href").ShouldBe("/reports/1"));
        layout.FindAll("[data-link='report:2']").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_report_appears_and_disappears_when_the_provider_signals_a_change()
    {
        var provider = Substitute.For<INavigationTargetProvider>();
        provider.Kind.Returns("report");
        provider.OpenableAsync(Arg.Any<IEnumerable<string>>(), Arg.Any<CancellationToken>()).Returns((IReadOnlySet<string>)new HashSet<string>());
        provider.Href("1").Returns("/reports/1");
        Services.AddSingleton(provider);
        Configure("""[{"id":"report:1","placement":"Bar","link":{"title":"One","icon":"x","target":"report:1"}}]""");
        var layout = RenderLayout();
        layout.WaitForAssertion(() => layout.Find("[data-testid='user-menu']"));
        layout.FindAll("a[data-link='report:1']").ShouldBeEmpty();

        // shared with the user: the entry shows up
        provider.OpenableAsync(Arg.Any<IEnumerable<string>>(), Arg.Any<CancellationToken>()).Returns((IReadOnlySet<string>)new HashSet<string> { "1" });
        provider.Changed += Raise.Event<Action>();
        layout.WaitForAssertion(() => layout.Find("a[data-link='report:1']"), TimeSpan.FromSeconds(5));

        // unshared again: it goes
        provider.OpenableAsync(Arg.Any<IEnumerable<string>>(), Arg.Any<CancellationToken>()).Returns((IReadOnlySet<string>)new HashSet<string>());
        provider.Changed += Raise.Event<Action>();
        layout.WaitForAssertion(() => layout.FindAll("a[data-link='report:1']").ShouldBeEmpty(), TimeSpan.FromSeconds(5));
        await Task.CompletedTask;
    }

    [Theory]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("//evil.example", false)]
    [InlineData("mailto:a@b.c", false)]
    [InlineData("https://x.example/a", true)]
    [InlineData("http://x.example", true)]
    [InlineData("/docs", true)]
    public void Only_relative_and_http_addresses_are_links(string? address, bool valid) => NavLinkDialog.IsAddress(address).ShouldBe(valid);

    [Fact]
    public void A_hand_edited_script_address_is_never_rendered()
    {
        Configure("""[{"id":"link:1","placement":"Bar","link":{"title":"Bad","icon":"x","href":"javascript:alert(1)"}}]""");

        var layout = RenderLayout();

        layout.WaitForAssertion(() => layout.Find("[data-testid='user-menu']"));
        layout.FindAll("[data-link='link:1']").ShouldBeEmpty();
    }

    [Fact]
    public async Task Overflow_link_is_a_menu_entry()
    {
        Configure("""[{"id":"link:1","placement":"Overflow","link":{"title":"Docs","icon":"x","href":"/docs"}}]""");

        var layout = RenderLayout();

        layout.WaitForAssertion(() => layout.Find("[data-testid='app-bar-more']"));
        layout.FindAll("[data-link='link:1']").ShouldBeEmpty();
        await layout.Find("[data-testid='app-bar-more'] button").ClickAsync(new());
        layout.WaitForAssertion(() => layout.Find("[data-link='link:1']").TextContent.ShouldContain("Docs"));
    }

    private sealed class Bar : IAppBarContributor
    {
        public IEnumerable<AppBarItem> Items => [new(typeof(LayoutCustomizationTests.LanguageSwitch))];
    }
}
