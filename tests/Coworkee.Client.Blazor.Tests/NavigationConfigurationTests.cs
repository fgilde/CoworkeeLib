using AngleSharp.Dom;
using Bunit;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Client.Blazor.Pages.Admin;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts.Features;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Realtime;
using Coworkee.Contracts.Settings;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using MudBlazor.Extensions.Components;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

public sealed class NavigationConfigurationTests : ClientTestBase
{
    // the code's navigation as the tree shows it: top level links, then the sections with their links
    private const string Defaults = "/docs,Billing[/billing/invoices],Shop[/shop/orders,/shop/products]";

    private readonly IRenderedComponent<MudDialogProvider> _dialogs;
    private readonly IRenderedComponent<MudPopoverProvider> _popovers;
    private readonly INavigationTargetProvider _provider = Substitute.For<INavigationTargetProvider>();

    // links a test adds before it renders the page
    private readonly List<CoworkeeNavItem> _more = [];

    public NavigationConfigurationTests()
    {
        Services.AddSingleton<INavigationContributor>(new More(_more));
        Services.AddSingleton<INavigationContributor>(new LayoutCustomizationTests.StaticNavigation(
            new CoworkeeNavItem("Docs", "/docs", Icons.Material.Outlined.MenuBook),
            new CoworkeeNavItem("Orders", "/shop/orders", Icons.Material.Outlined.Receipt, Permission: "Shop.Orders", Group: "Shop"),
            new CoworkeeNavItem("Products", "/shop/products", Icons.Material.Outlined.Inventory, Group: "Shop"),
            new CoworkeeNavItem("Invoices", "/billing/invoices", Icons.Material.Outlined.RequestQuote, Group: "Billing"),
            new CoworkeeNavItem("Secret", "/secret", Icons.Material.Outlined.Lock, Group: "Shop")));
        Services.Configure<NavigationMenuOptions>(o => o.Hide("/secret"));
        // the administrator has none of the links' permissions: the editor still lists them all
        AddAuthorization().SetAuthorized("Ada");
        _provider.Kind.Returns("report");
        _provider.Label.Returns("Reports");
        _provider.Icon.Returns(Icons.Material.Outlined.Assessment);
        _provider.PickableAsync(Arg.Any<CancellationToken>()).Returns((IReadOnlyList<NavigationTarget>)[new NavigationTarget("7", "Sales", "Group X")]);
        Services.AddSingleton(_provider);
        Setting(null);
        _popovers = Render<MudPopoverProvider>();
        Render<MudSnackbarProvider>();
        _dialogs = Render<MudDialogProvider>();
    }

    private FakeRealtimeConnection Realtime => Services.GetRequiredService<FakeRealtimeConnection>();

    private void Setting(string? json) =>
        Api.GetSettingsAsync(SettingScope.Global, default).ReturnsForAnyArgs([new SettingValueDto(NavigationSettings.Items, json, json is not null)]);

    private IRenderedComponent<NavigationConfiguration> RenderPage()
    {
        var page = Render<NavigationConfiguration>();
        page.WaitForAssertion(() => page.Find("[data-nav-item='/docs']"));
        return page;
    }

    private static MudExTreeEdit<NavNode> Tree(IRenderedComponent<NavigationConfiguration> page) => page.FindComponent<MudExTreeEdit<NavNode>>().Instance;

    private static IEnumerable<NavNode> All(IEnumerable<NavNode> list) => list.SelectMany(n => n.Children is null ? new[] { n } : All(n.Children).Prepend(n));

    // a link by its key, a section by its path
    private static NavNode NodeOf(IRenderedComponent<NavigationConfiguration> page, string key) =>
        All(Tree(page).Items).Single(n => n.Entry?.Key == key || n.Section?.Path == key);

    // the tree as the administrator sees it: links by key ("(hidden)" when hidden), sections by path with their content
    private static string Structure(IRenderedComponent<NavigationConfiguration> page)
    {
        static string Of(IEnumerable<NavNode> list) =>
            string.Join(",", list.Select(n => n.Entry is { } e ? e.Key + (e.Hidden ? "(hidden)" : string.Empty) : $"{n.Section!.Path}[{Of(n.Children!)}]"));
        return Of(Tree(page).Items);
    }

    // the row of a link or section in the tree
    private static IElement Row(IRenderedComponent<NavigationConfiguration> page, string key) =>
        page.Find($"[data-nav-item='{key}'], [data-nav-section='{key}']").Closest(".mud-ex-tree-edit-node")!;

    private async Task OpenMenuAsync(IRenderedComponent<NavigationConfiguration> page, string key)
    {
        await Row(page, key).QuerySelector(".mud-ex-tree-edit-node-menu button")!.ClickAsync(new());
        _popovers.WaitForElement(".mud-menu-item");
    }

    private async Task ActAsync(IRenderedComponent<NavigationConfiguration> page, string key, string action)
    {
        await OpenMenuAsync(page, key);
        if (action.StartsWith("nav-move-", StringComparison.Ordinal) && action != "nav-move-top")
        {
            await OpenMoveIntoAsync();
        }

        _popovers.WaitForElement($"[data-testid='{action}']");
        await _popovers.InvokeAsync(() => _popovers.Find($"[data-testid='{action}']").ClickAsync(new()));
    }

    // the sections to move into sit in a submenu of the node's menu
    private async Task OpenMoveIntoAsync()
    {
        await _popovers.InvokeAsync(() => _popovers.Find("[data-testid='nav-move-into']").PointerEnterAsync(new()));
        _popovers.WaitForElement("[data-testid^='nav-move-']:not([data-testid='nav-move-into']):not([data-testid='nav-move-top'])");
    }

    private string[] BuiltInEntries() => _popovers.FindAll(".mud-menu-item").Select(i => i.TextContent.Split(" Ctrl")[0].Trim()).ToArray();

    // the editor's own menu entries (Delete, Move up, ...) by their text
    private IElement MenuItem(string text) => _popovers.FindAll(".mud-menu-item").First(i => i.TextContent.Contains(text, StringComparison.Ordinal));

    private Task MoveAsync(IRenderedComponent<NavigationConfiguration> page, string key, string? into, int index) =>
        page.InvokeAsync(() => Tree(page).MoveAsync(NodeOf(page, key), into is null ? null! : NodeOf(page, into), index));

    private Task SaveAsync(IRenderedComponent<NavigationConfiguration> page) => page.Find("[data-testid='nav-save']").ClickAsync(new());

    private Task SavedAsync(Func<List<NavItemSetting>, bool> check) =>
        Api.Received(1).SetSettingsAsync(SettingScope.Global, Arg.Is<IReadOnlyDictionary<string, string?>>(v => check(NavigationItems.Parse(v[NavigationSettings.Items]).ToList())), Arg.Any<CancellationToken>());

    // what the last save sent, fed back as the setting the page loads next
    private string? LastSaved() =>
        ((IReadOnlyDictionary<string, string?>)Api.ReceivedCalls().Last(c => c.GetMethodInfo().Name == nameof(Api.SetSettingsAsync)).GetArguments()[1]!)[NavigationSettings.Items];

    [Fact]
    public void The_editor_is_a_tree_whose_sections_tell_screen_readers_whether_they_are_open()
    {
        var page = RenderPage();

        page.Find("[role='tree']");
        var section = page.Find("[data-nav-section='Shop']").Closest("[role='treeitem']");
        section.ShouldNotBeNull();
        section!.GetAttribute("aria-expanded").ShouldBeOneOf("true", "false");
    }

    [Fact]
    public void Save_discard_and_reset_stay_in_view_at_the_bottom_while_the_tree_scrolls()
    {
        var page = RenderPage();

        var bar = page.Find(".cw-sticky-actions[role='toolbar']");
        bar.QuerySelectorAll("[data-testid]").Select(b => b.GetAttribute("data-testid")).ShouldBe(["nav-reset", "nav-discard", "nav-save"]);
    }

    [Fact]
    public void Lists_every_contributed_link_in_its_section()
    {
        var page = RenderPage();

        Structure(page).ShouldBe(Defaults);
        page.FindAll("[data-nav-item], [data-nav-section]").Select(e => e.GetAttribute("data-nav-item") ?? e.GetAttribute("data-nav-section"))
            .ShouldBe(["/docs", "Billing", "/billing/invoices", "Shop", "/shop/orders", "/shop/products"]);
        // hidden in code: not configurable
        page.FindAll("[data-nav-item='/secret']").ShouldBeEmpty();
    }

    // a link whose module is off in this app (its permission is not defined) is marked, and still arranged and hidden like any other
    [Fact]
    public async Task Links_of_a_module_this_app_has_off_are_marked_and_stay_arrangeable()
    {
        Api.GetPermissionDefinitionsAsync(Arg.Any<CancellationToken>()).Returns(
            [new PermissionGroupDto("Mail", "Mail", [new PermissionDto("Mail.A", "A", [])])]);
        var page = RenderPage();

        page.WaitForAssertion(() => page.Find("[data-nav-item='/shop/orders'] [data-testid='nav-unavailable']"));
        page.FindAll("[data-nav-item='/shop/products'] [data-testid='nav-unavailable']").ShouldBeEmpty();
        await ActAsync(page, "/shop/orders", "nav-hide");
        await MoveAsync(page, "/shop/orders", null, 0);
        await SaveAsync(page);

        await SavedAsync(rows => rows.Single(r => r.Key == "/shop/orders") is { Hidden: true, Section: null });
    }

    // the navigation is the installation's: only a feature no module defines marks a link, not a feature the administrator's tenant has off or a
    // link's own check for him
    [Fact]
    public void Only_features_the_app_does_not_define_mark_a_link()
    {
        _more.AddRange(
        [
            new CoworkeeNavItem("Beta", "/shop/beta", Icons.Material.Outlined.Science, Feature: "Shop.Beta", Group: "Shop"),
            new CoworkeeNavItem("Leads", "/crm/leads", Icons.Material.Outlined.People, Feature: "Crm.Leads", Group: "Shop"),
            new CoworkeeNavItem("Mine", "/shop/mine", Icons.Material.Outlined.Person, Group: "Shop", Visible: _ => Task.FromResult(false)),
        ]);
        FeaturesApi.GetDefinitionsAsync(Arg.Any<CancellationToken>()).Returns(
            [new FeatureGroupDto("Shop", "Shop", [new FeatureDefinitionDto("Shop.Beta", "Beta", null, FeatureType.Bool, "false")])]);
        FeaturesApi.GetFeaturesAsync(Arg.Any<CancellationToken>()).Returns(new Dictionary<string, string?> { ["Shop.Beta"] = "false" });

        var page = RenderPage();

        page.WaitForAssertion(() => page.Find("[data-nav-item='/crm/leads'] [data-testid='nav-unavailable']"));
        page.FindAll("[data-nav-item='/shop/beta'] [data-testid='nav-unavailable']").ShouldBeEmpty();
        page.FindAll("[data-nav-item='/shop/mine'] [data-testid='nav-unavailable']").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_stored_navigation_comes_back_unchanged_when_saved_without_changes()
    {
        var group = Guid.CreateVersion7();
        Api.GetGroupsAsync(Arg.Any<Coworkee.Contracts.PageRequest>(), Arg.Any<CancellationToken>()).Returns(
            new Coworkee.Contracts.PagedResult<GroupDto>([new GroupDto(group, "Team", null, [], [])], 1, 1, 200));
        var stored = NavigationItems.Serialize(
        [
            new NavItemSetting(Section: "Shop", Title: "Store", Icon: Icons.Material.Outlined.Store),
            new NavItemSetting(Section: "Shop/Insights"),
            new NavItemSetting(Section: "Billing"),
            new NavItemSetting("/shop/products"),
            new NavItemSetting("link:1", Title: "Help", Icon: Icons.Material.Outlined.Help, Href: "https://example.com", OpenMode: NavOpenMode.InLayout),
            new NavItemSetting("/shop/orders", "Shop", Hidden: true, Permissions: ["Mail.A", "Mail.B"], Match: PermissionMatch.All),
            new NavItemSetting("report:7", "Shop", Title: "Sales", Icon: Icons.Material.Outlined.Assessment, Target: "report:7"),
            new NavItemSetting("/billing/invoices", "Shop/Insights", Title: "Bills", Groups: [group]),
            new NavItemSetting("/docs", "Billing", OpenMode: NavOpenMode.Standalone),
        ]);
        Setting(stored);
        var page = RenderPage();
        Structure(page).ShouldBe("/shop/products,link:1,Shop[/shop/orders(hidden),report:7,Shop/Insights[/billing/invoices]],Billing[/docs]");
        page.Find("[data-nav-section='Shop']").TextContent.ShouldContain("Store");

        await SaveAsync(page);

        LastSaved().ShouldBe(stored);
    }

    // a link of a module this client lacks and properties a newer version wrote: the editor cannot show them, a save keeps them where they were
    [Fact]
    public async Task A_save_keeps_rows_and_properties_this_client_does_not_know()
    {
        Setting("""
            [{"section":"Shop","future":{"x":1}},
             {"key":"/shop/products","section":"Shop"},
             {"key":"/crm/leads","section":"Shop","title":"Leads","badge":"new"},
             {"key":"/shop/orders","section":"Shop","later":true},
             {"key":"link:9","href":"javascript:alert(1)"}]
            """);
        var page = RenderPage();
        page.FindAll("[data-nav-item='/crm/leads']").ShouldBeEmpty();

        await MoveAsync(page, "/docs", "Billing", 0);
        await SaveAsync(page);

        var rows = NavigationItems.Parse(LastSaved());
        var keys = rows.Where(r => r.Key is not null).Select(r => r.Key).ToList();
        keys.IndexOf("/crm/leads").ShouldBe(keys.IndexOf("/shop/products") + 1);
        rows.Single(r => r.Key == "/crm/leads").Extra!["badge"].GetString().ShouldBe("new");
        rows.Single(r => r.Key == "/shop/orders").Extra!["later"].GetBoolean().ShouldBeTrue();
        rows.Single(r => r.Key is null && r.Section == "Shop").Extra!["future"].GetProperty("x").GetInt32().ShouldBe(1);
        rows.Single(r => r.Key == "/docs").Section.ShouldBe("Billing");
        // an own link with an address that is no address was never an entry: not carried
        keys.ShouldNotContain("link:9");
    }

    [Fact]
    public async Task Rows_saved_with_new_tab_read_as_a_new_tab_and_save_the_open_mode()
    {
        Setting("""[{"key":"link:1","title":"Help","href":"/help","newTab":true}]""");
        var page = RenderPage();
        page.Find("[data-nav-item='link:1'] [data-testid='nav-new-tab']");

        await SaveAsync(page);

        LastSaved()!.ShouldNotContain("newTab");
        await SavedAsync(rows => rows.Single(r => r.Key == "link:1").OpenMode == NavOpenMode.Standalone);
    }

    [Fact]
    public async Task Dragging_moves_links_between_sections_and_saves_their_place_and_order()
    {
        var page = RenderPage();

        await MoveAsync(page, "/shop/orders", "Billing", 0);
        await MoveAsync(page, "/docs", "Shop", 1);

        page.WaitForAssertion(() => Structure(page).ShouldBe("Billing[/shop/orders,/billing/invoices],Shop[/shop/products,/docs]"));
        await SaveAsync(page);

        await SavedAsync(rows =>
            rows.Single(r => r.Key == "/shop/orders").Section == "Billing"
            && rows.Single(r => r.Key == "/docs").Section == "Shop"
            && rows.FindIndex(r => r.Key == "/shop/orders") < rows.FindIndex(r => r.Key == "/billing/invoices")
            && rows.FindIndex(r => r.Key == "/shop/products") < rows.FindIndex(r => r.Key == "/docs"));
    }

    [Fact]
    public async Task Links_stay_before_the_sub_sections_of_their_list()
    {
        var page = RenderPage();
        var tree = Tree(page);

        // after a section in its own list: refused, the drop target does not light up
        (await page.InvokeAsync(() => tree.MoveAsync(NodeOf(page, "/docs"), null!, 2))).ShouldBeFalse();
        // a section before a link: refused as well
        (await page.InvokeAsync(() => tree.MoveAsync(NodeOf(page, "Billing"), null!, 0))).ShouldBeFalse();
        // into another list anywhere: it lands after the links there, before the sections
        await MoveAsync(page, "Billing", "Shop", 0);
        await MoveAsync(page, "/docs", "Shop", int.MaxValue);

        page.WaitForAssertion(() => Structure(page).ShouldBe("Shop[/shop/orders,/shop/products,/docs,Shop/Billing[/billing/invoices]]"));
    }

    [Fact]
    public async Task The_keyboard_moves_the_focused_link_and_section()
    {
        var page = RenderPage();

        await Row(page, "/shop/products").KeyDownAsync(new KeyboardEventArgs { Key = "ArrowUp", CtrlKey = true });
        page.WaitForAssertion(() => Structure(page).ShouldBe("/docs,Billing[/billing/invoices],Shop[/shop/products,/shop/orders]"));
        await Row(page, "Shop").KeyDownAsync(new KeyboardEventArgs { Key = "ArrowUp", CtrlKey = true });
        page.WaitForAssertion(() => Structure(page).ShouldBe("/docs,Shop[/shop/products,/shop/orders],Billing[/billing/invoices]"));
        // the first section does not move above the links
        await Row(page, "Shop").KeyDownAsync(new KeyboardEventArgs { Key = "ArrowUp", CtrlKey = true });
        // Ctrl+Left takes a link out of its section
        await Row(page, "/shop/orders").KeyDownAsync(new KeyboardEventArgs { Key = "ArrowLeft", CtrlKey = true });

        page.WaitForAssertion(() => Structure(page).ShouldBe("/docs,/shop/orders,Shop[/shop/products],Billing[/billing/invoices]"));
        await SaveAsync(page);
        await SavedAsync(rows => rows.Where(r => r.Key == null).Select(r => r.Section).SequenceEqual(new[] { "Shop", "Billing" })
            && rows.Single(r => r.Key == "/shop/orders").Section == null);
    }

    [Fact]
    public async Task The_menu_moves_a_link_into_a_section_and_to_the_top_level()
    {
        var page = RenderPage();

        await ActAsync(page, "/docs", "nav-move-Shop");
        page.WaitForAssertion(() => Structure(page).ShouldBe("Billing[/billing/invoices],Shop[/shop/orders,/shop/products,/docs]"));
        // not offered where it is
        await OpenMenuAsync(page, "/docs");
        await OpenMoveIntoAsync();
        _popovers.FindAll("[data-testid='nav-move-Shop']").ShouldBeEmpty();
        await _popovers.InvokeAsync(() => _popovers.Find("[data-testid='nav-move-top']").ClickAsync(new()));

        page.WaitForAssertion(() => Structure(page).ShouldBe(Defaults));
    }

    [Fact]
    public async Task A_nested_section_takes_its_links_and_sub_sections_along_and_stays_there_after_loading_again()
    {
        var page = RenderPage();
        await MoveAsync(page, "Billing", "Shop", int.MaxValue);
        page.WaitForAssertion(() => page.Find("[data-nav-section='Shop/Billing']"));
        page.FindAll("[data-nav-section='Billing']").ShouldBeEmpty();
        await SaveAsync(page);
        await SavedAsync(rows => rows.Single(r => r.Key == "/billing/invoices").Section == "Shop/Billing" && rows.All(r => r.Section != "Billing"));

        Setting(LastSaved());
        var reloaded = RenderPage();

        Structure(reloaded).ShouldBe("/docs,Shop[/shop/orders,/shop/products,Shop/Billing[/billing/invoices]]");
    }

    [Fact]
    public async Task A_section_does_not_go_beside_one_of_its_name()
    {
        Setting(NavigationItems.Serialize([new NavItemSetting(Section: "Shop/Billing")]));
        var page = RenderPage();
        Structure(page).ShouldBe("/docs,Billing[/billing/invoices],Shop[/shop/orders,/shop/products,Shop/Billing[]]");

        (await page.InvokeAsync(() => Tree(page).MoveAsync(NodeOf(page, "Billing"), NodeOf(page, "Shop"), int.MaxValue))).ShouldBeFalse();
        await OpenMenuAsync(page, "Billing");
        await OpenMoveIntoAsync();
        _popovers.FindAll("[data-testid='nav-move-Shop']").ShouldBeEmpty();
        _popovers.Find("[data-testid='nav-move-Shop/Billing']");
    }

    // the number beside a section is what it shows, its sub-sections included: a parent of sections only does not read as empty
    [Fact]
    public void A_section_counts_the_links_it_shows_with_those_of_its_sub_sections()
    {
        Setting(NavigationItems.Serialize([new NavItemSetting("/billing/invoices", "Shop/Billing"), new NavItemSetting("/shop/orders", "Shop/Billing", Hidden: true)]));
        var page = RenderPage();
        Structure(page).ShouldBe("/docs,Shop[/shop/products,Shop/Billing[/billing/invoices,/shop/orders(hidden)]]");

        page.Find("[data-nav-section='Shop']").TextContent.ShouldContain("2 links");
        page.Find("[data-nav-section='Shop/Billing']").TextContent.ShouldContain("1 link");
        page.Find("[data-nav-section='Shop/Billing']").TextContent.ShouldNotContain("1 links");
    }

    [Fact]
    public async Task Contributed_links_are_hidden_not_deleted_and_own_ones_are_deleted()
    {
        Setting("""[{"key":"link:1","title":"Help","href":"/help"}]""");
        var page = RenderPage();

        await OpenMenuAsync(page, "/docs");
        // what a node cannot do is left out (HideDisallowedActions); the tree's own rename is not offered (Actions)
        BuiltInEntries().ShouldNotContain("Delete");
        BuiltInEntries().ShouldNotContain("Rename");
        await _popovers.InvokeAsync(() => _popovers.Find("[data-testid='nav-hide']").ClickAsync(new()));
        page.WaitForAssertion(() => page.Find("[data-nav-item='/docs'] [data-testid='nav-hidden']"));
        // the Delete key does nothing on a contributed link
        await Row(page, "/docs").KeyDownAsync(new KeyboardEventArgs { Key = "Delete" });
        page.Find("[data-nav-item='/docs']");

        // own links have no Hide: they are deleted
        await OpenMenuAsync(page, "link:1");
        _popovers.FindAll("[data-testid='nav-hide']").ShouldBeEmpty();
        await _popovers.InvokeAsync(() => MenuItem("Delete").ClickAsync(new()));
        page.WaitForAssertion(() => page.FindAll("[data-nav-item='link:1']").ShouldBeEmpty());
        await SaveAsync(page);

        await SavedAsync(rows => rows.Single(r => r.Key == "/docs").Hidden && rows.All(r => r.Key != "link:1"));

        await ActAsync(page, "/docs", "nav-show");
        page.WaitForAssertion(() => page.FindAll("[data-nav-item='/docs'] [data-testid='nav-hidden']").ShouldBeEmpty());
    }

    [Fact]
    public async Task A_hidden_link_keeps_its_section_and_place()
    {
        var page = RenderPage();
        await ActAsync(page, "/shop/orders", "nav-hide");
        page.WaitForAssertion(() => Structure(page).ShouldBe("/docs,Billing[/billing/invoices],Shop[/shop/orders(hidden),/shop/products]"));
        // a section counts only the links that show
        page.Find("[data-nav-section='Shop']").TextContent.ShouldContain("1");
        await SaveAsync(page);

        await SavedAsync(rows => rows.Single(r => r.Key == "/shop/orders") is { Hidden: true, Section: "Shop" }
            && rows.FindIndex(r => r.Key == "/shop/orders") < rows.FindIndex(r => r.Key == "/shop/products"));
    }

    // the icon goes through the picker's value: its popover is MudEx's, not what is tested here
    private async Task EditInDialogAsync(string title, string icon)
    {
        _dialogs.WaitForElement("input[data-testid='nav-link-title']");
        await _dialogs.InvokeAsync(() => _dialogs.Find("input[data-testid='nav-link-title']").InputAsync(new() { Value = title }));
        var picker = _dialogs.FindComponent<MudBlazor.Extensions.Components.MudExIconPicker>();
        await _dialogs.InvokeAsync(() => picker.Instance.ValueChanged.InvokeAsync(icon));
        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-testid='nav-link-apply']").ClickAsync(new()));
    }

    [Fact]
    public async Task Rename_and_icon_save()
    {
        var page = RenderPage();

        await ActAsync(page, "/shop/orders", "nav-edit");
        _dialogs.WaitForElement("input[data-testid='nav-link-title']");
        // the menu closed when the dialog opened, it does not wait behind it
        _popovers.WaitForAssertion(() => _popovers.FindAll("[data-testid='nav-edit']").ShouldBeEmpty());
        // a contributed link keeps its address
        _dialogs.FindAll("input[data-testid='nav-link-href']").ShouldBeEmpty();
        await EditInDialogAsync("Bestellungen", Icons.Material.Outlined.Help);
        page.WaitForAssertion(() => page.Find("[data-nav-item='/shop/orders']").TextContent.ShouldContain("Bestellungen"));

        await ActAsync(page, "Shop", "nav-edit");
        await EditInDialogAsync("Store", Icons.Material.Outlined.Store);
        page.WaitForAssertion(() => page.Find("[data-nav-section='Shop']").TextContent.ShouldContain("Store"));
        await SaveAsync(page);

        await SavedAsync(rows =>
            rows.Single(r => r.Key == "/shop/orders").Title == "Bestellungen"
            && rows.Single(r => r.Key == "/shop/orders").Icon == Icons.Material.Outlined.Help
            && rows.Single(r => r.Key == "/shop/products").Title == null
            && rows.Single(r => r.Key == "/shop/products").Icon == null
            // renaming keeps the path: the links of the section stay in it
            && rows.Single(r => r.Key == null && r.Section == "Shop").Title == "Store"
            && rows.Single(r => r.Key == null && r.Section == "Shop").Icon == Icons.Material.Outlined.Store
            && rows.Single(r => r.Key == "/shop/products").Section == "Shop");
    }

    [Fact]
    public async Task Visible_for_shows_the_lock_and_saves_rule()
    {
        Api.GetPermissionDefinitionsAsync(Arg.Any<CancellationToken>()).Returns(
            [new PermissionGroupDto("Mail", "Mail", [new PermissionDto("Mail.A", "A", []), new PermissionDto("Mail.B", "B", [])])]);
        var page = RenderPage();
        page.FindAll("[data-nav-item='/docs'] [data-testid='nav-access-badge']").ShouldBeEmpty();

        await ActAsync(page, "/docs", "nav-access");
        _dialogs.WaitForElement("[data-testid='visible-for-dialog'] [data-picker-permission='Mail.A'] input");
        _popovers.WaitForAssertion(() => _popovers.FindAll("[data-testid='nav-access']").ShouldBeEmpty());
        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-testid='visible-for-dialog'] [data-picker-permission='Mail.A'] input").ChangeAsync(new() { Value = true }));
        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-testid='visible-for-apply']").ClickAsync(new()));

        page.WaitForAssertion(() => page.Find("[data-nav-item='/docs'] [data-testid='nav-access-badge']"));
        page.Find("[data-nav-item='/docs'] [data-testid='nav-access-summary']").TextContent.ShouldContain("Mail.A");
        await SaveAsync(page);

        await SavedAsync(rows =>
            rows.Single(r => r.Key == "/docs").Permissions!.SequenceEqual(new[] { "Mail.A" })
            && rows.Single(r => r.Key == "/shop/products").Permissions == null);
    }

    [Fact]
    public async Task Group_names_show_and_only_edited_rules_lose_groups_the_administrator_cannot_see()
    {
        Guid mine = Guid.CreateVersion7(), foreign = Guid.CreateVersion7();
        Setting($$"""[{"key":"/docs","groups":["{{foreign}}"]},{"key":"/shop/products","section":"Shop","groups":["{{mine}}","{{foreign}}"]}]""");
        Api.GetGroupsAsync(Arg.Any<Coworkee.Contracts.PageRequest>(), Arg.Any<CancellationToken>()).Returns(
            new Coworkee.Contracts.PagedResult<GroupDto>([new GroupDto(mine, "Mine", null, [], [])], 1, 1, 200));
        var page = RenderPage();
        page.WaitForAssertion(() => page.Find("[data-nav-item='/shop/products'] [data-testid='nav-access-groups']").TextContent.ShouldContain("Mine +1"));
        page.Find("[data-nav-item='/docs'] [data-testid='nav-access-groups']").TextContent.ShouldContain("1 group");

        // the products rule is opened and saved unchanged: its unknown group goes, the untouched docs rule of another administrator stays
        await ActAsync(page, "/shop/products", "nav-access");
        _dialogs.WaitForElement("[data-testid='visible-for-apply']");
        _dialogs.Find("[data-testid='visible-for-dialog']").TextContent.ShouldContain("Mine");
        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-testid='visible-for-apply']").ClickAsync(new()));
        _dialogs.WaitForAssertion(() => _dialogs.FindAll("[data-testid='visible-for-apply']").ShouldBeEmpty());
        await SaveAsync(page);

        await SavedAsync(rows =>
            rows.Single(r => r.Key == "/docs").Groups!.SequenceEqual(new[] { foreign })
            && rows.Single(r => r.Key == "/shop/products").Groups!.SequenceEqual(new[] { mine }));
    }

    [Fact]
    public async Task Inherited_access_shown_for_a_report_entry()
    {
        Setting("""[{"key":"report:7","target":"report:7","section":"Shop","title":"Sales"}]""");
        var page = RenderPage();
        Structure(page).ShouldContain("Shop[/shop/orders,/shop/products,report:7]");

        await ActAsync(page, "report:7", "nav-access");
        _dialogs.WaitForElement("[data-testid='visible-for-inherited']");
        _dialogs.Find("[data-testid='visible-for-inherited']").TextContent.ShouldContain("Group X");
        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-testid='visible-for-cancel']").ClickAsync(new()));
        _dialogs.WaitForAssertion(() => _dialogs.FindAll("[data-testid='visible-for-inherited']").ShouldBeEmpty());

        // a contributed link: what its code needs
        await ActAsync(page, "/shop/orders", "nav-access");
        _dialogs.WaitForElement("[data-testid='visible-for-inherited']");
        _dialogs.Find("[data-testid='visible-for-inherited']").TextContent.ShouldContain("Shop.Orders");
        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-testid='visible-for-cancel']").ClickAsync(new()));
    }

    private async Task AddSectionAsync(IRenderedComponent<NavigationConfiguration> page, string title)
    {
        var adding = page.InvokeAsync(() => page.Find("[data-testid='nav-add-section']").ClickAsync(new()));
        _dialogs.WaitForElement("input[data-testid='nav-link-title']");
        await _dialogs.InvokeAsync(() => _dialogs.Find("input[data-testid='nav-link-title']").InputAsync(new() { Value = title }));
        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-testid='nav-link-apply']").ClickAsync(new()));
        await adding;
    }

    [Fact]
    public async Task New_sections_go_into_the_selected_section_and_get_a_free_name()
    {
        var page = RenderPage();

        await AddSectionAsync(page, "Insights");
        page.WaitForAssertion(() => Structure(page).ShouldEndWith(",Insights[]"));
        // the new section is selected: the next one goes into it
        await AddSectionAsync(page, "Insights");
        page.WaitForAssertion(() => Structure(page).ShouldEndWith(",Insights[Insights/Insights[]]"));
        await page.InvokeAsync(() => Tree(page).SelectAsync(NodeOf(page, "/shop/orders")));
        await AddSectionAsync(page, "Billing");
        await page.InvokeAsync(() => Tree(page).SelectAsync(null!));
        await AddSectionAsync(page, "Billing");

        page.WaitForAssertion(() => Structure(page).ShouldBe(
            "/docs,Billing[/billing/invoices],Shop[/shop/orders,/shop/products,Shop/Billing[]],Insights[Insights/Insights[]],Billing 2[]"));
        await SaveAsync(page);
        await SavedAsync(rows => rows.Single(r => r.Section == "Billing 2").Title == "Billing" && rows.Any(r => r.Section == "Shop/Billing"));
    }

    [Fact]
    public async Task A_section_name_without_letters_is_rejected()
    {
        var page = RenderPage();

        await AddSectionAsync(page, " / ");

        Structure(page).ShouldBe(Defaults);
    }

    [Fact]
    public async Task A_section_is_deleted_only_without_links_that_show_and_its_hidden_links_move_to_its_parent()
    {
        var page = RenderPage();
        await AddSectionAsync(page, "Insights");
        await MoveAsync(page, "Insights", "Shop", int.MaxValue);
        await MoveAsync(page, "/docs", "Shop/Insights", 0);

        await OpenMenuAsync(page, "Shop/Insights");
        BuiltInEntries().ShouldNotContain("Delete");
        // the last node cannot move down: left out, not an entry that does nothing
        BuiltInEntries().ShouldNotContain("Move down");
        BuiltInEntries().ShouldContain("Outdent");
        await Row(page, "Shop/Insights").QuerySelector(".mud-ex-tree-edit-node-menu button")!.ClickAsync(new());

        await ActAsync(page, "/docs", "nav-hide");
        await OpenMenuAsync(page, "Shop/Insights");
        await _popovers.InvokeAsync(() => MenuItem("Delete").ClickAsync(new()));

        page.WaitForAssertion(() => Structure(page).ShouldBe("Billing[/billing/invoices],Shop[/shop/orders,/shop/products,/docs(hidden)]"));
        await SaveAsync(page);
        await SavedAsync(rows => rows.Single(r => r.Key == "/docs") is { Section: "Shop", Hidden: true } && rows.All(r => r.Section != "Shop/Insights"));
    }

    [Fact]
    public async Task A_deleted_code_section_stays_gone_after_saving_and_loading_again()
    {
        var page = RenderPage();
        await MoveAsync(page, "/billing/invoices", "Shop", 0);
        await OpenMenuAsync(page, "Billing");
        await _popovers.InvokeAsync(() => MenuItem("Delete").ClickAsync(new()));
        page.WaitForAssertion(() => page.FindAll("[data-nav-section='Billing']").ShouldBeEmpty());
        await SaveAsync(page);

        Setting(LastSaved());
        var reloaded = RenderPage();

        Structure(reloaded).ShouldBe("/docs,Shop[/billing/invoices,/shop/orders,/shop/products]");
    }

    [Fact]
    public async Task Missing_report_entry_marked_and_removable()
    {
        Setting("""[{"key":"report:9","target":"report:9","section":"Shop","title":"Gone"}]""");
        var page = RenderPage();
        // not offered to the administrator: gone, or a report they cannot see
        page.Find("[data-nav-item='report:9'] [data-testid='nav-missing']").GetAttribute("aria-label").ShouldNotBeNullOrEmpty();
        page.FindAll("[data-nav-item='report:7']").ShouldBeEmpty();

        // it can still be moved; kept until deleted
        await ActAsync(page, "report:9", "nav-move-top");
        page.WaitForAssertion(() => Structure(page).ShouldStartWith("/docs,report:9,"));
        await SaveAsync(page);
        await SavedAsync(rows => rows.Single(r => r.Key == "report:9").Section == null);

        await OpenMenuAsync(page, "report:9");
        _popovers.Find("[data-testid='nav-access']");
        await _popovers.InvokeAsync(() => MenuItem("Delete").ClickAsync(new()));
        page.WaitForAssertion(() => page.FindAll("[data-nav-item='report:9']").ShouldBeEmpty());
        Api.ClearReceivedCalls();
        await SaveAsync(page);

        // nothing else changed: the default navigation is saved as none
        await Api.Received(1).SetSettingsAsync(SettingScope.Global, Arg.Is<IReadOnlyDictionary<string, string?>>(v => v[NavigationSettings.Items] == null), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Add_entry_and_add_link_add_own_entries_to_the_top_level_or_the_selected_section()
    {
        var page = RenderPage();

        await page.Find("[data-testid='nav-add-entry'] button").ClickAsync(new());
        _popovers.WaitForElement("[data-testid='nav-pick-report:7']");
        await _popovers.InvokeAsync(() => _popovers.Find("[data-testid='nav-pick-report:7']").ClickAsync(new()));
        page.WaitForAssertion(() => Structure(page).ShouldStartWith("/docs,report:7,Billing["));

        // a selected link: into its section, after its links
        await page.InvokeAsync(() => Tree(page).SelectAsync(NodeOf(page, "/billing/invoices")));
        var adding = page.InvokeAsync(() => page.Find("[data-testid='nav-add-link']").ClickAsync(new()));
        _dialogs.WaitForElement("input[data-testid='nav-link-href']");
        await _dialogs.InvokeAsync(() => _dialogs.Find("input[data-testid='nav-link-title']").InputAsync(new() { Value = "Help" }));
        await _dialogs.InvokeAsync(() => _dialogs.Find("input[data-testid='nav-link-href']").InputAsync(new() { Value = "https://example.com" }));
        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-testid='nav-link-apply']").ClickAsync(new()));
        await adding;
        page.WaitForAssertion(() => Structure(page).ShouldBe("/docs,report:7,Billing[/billing/invoices,link:1],Shop[/shop/orders,/shop/products]"));
        Tree(page).SelectedNode.ShouldBe(NodeOf(page, "link:1"));
        await SaveAsync(page);

        await SavedAsync(rows =>
            rows.Single(r => r.Key == "report:7").Target == "report:7" && rows.Single(r => r.Key == "report:7").Section == null
            && rows.Single(r => r.Key == "link:1") is { Href: "https://example.com", Title: "Help", Section: "Billing" });
    }

    [Fact]
    public async Task Reset_saves_an_empty_setting()
    {
        Setting("""[{"key":"/shop/orders","section":"Billing","title":"X"}]""");
        var page = RenderPage();
        Structure(page).ShouldContain("Billing[/billing/invoices,/shop/orders]");

        var resetting = page.InvokeAsync(() => page.Find("[data-testid='nav-reset']").ClickAsync(new()));
        await ConfirmAsync("Reset");
        await resetting;
        page.WaitForAssertion(() => Structure(page).ShouldBe(Defaults));
        await SaveAsync(page);

        await Api.Received(1).SetSettingsAsync(SettingScope.Global, Arg.Is<IReadOnlyDictionary<string, string?>>(v => v[NavigationSettings.Items] == null), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Reset_asks_first_and_cancel_keeps_the_arrangement()
    {
        Setting("""[{"key":"/shop/orders","section":"Billing","title":"X"}]""");
        var page = RenderPage();

        var resetting = page.InvokeAsync(() => page.Find("[data-testid='nav-reset']").ClickAsync(new()));
        _dialogs.WaitForAssertion(() => _dialogs.Markup.ShouldContain("Replace the navigation with the defaults?"));
        await ConfirmAsync("Cancel");
        await resetting;

        Structure(page).ShouldContain("Billing[/billing/invoices,/shop/orders]");
    }

    private async Task ConfirmAsync(string button)
    {
        _dialogs.WaitForAssertion(() => _dialogs.FindAll("button").ShouldContain(b => b.TextContent.Trim() == button));
        await _dialogs.InvokeAsync(() => _dialogs.FindAll("button").First(b => b.TextContent.Trim() == button).ClickAsync(new()));
    }

    [Fact]
    public async Task Discard_brings_back_what_is_stored()
    {
        var page = RenderPage();
        await MoveAsync(page, "/docs", "Shop", 0);

        await page.Find("[data-testid='nav-discard']").ClickAsync(new());

        page.WaitForAssertion(() => Structure(page).ShouldBe(Defaults));
        Row(page, "/shop/orders");
    }

    [Fact]
    public async Task Another_administrators_save_shows_unless_the_page_holds_changes()
    {
        var page = RenderPage();
        page.WaitForAssertion(() => Realtime.Invocations.ShouldContain((RealtimeHubMethods.Subscribe, SettingTopics.Global)));

        Setting("""[{"key":"/docs","section":"Billing"}]""");
        Realtime.Push(SettingTopics.Global);
        page.WaitForAssertion(() => Structure(page).ShouldBe("Billing[/docs,/billing/invoices],Shop[/shop/orders,/shop/products]"));

        // with a change of its own the page keeps it: saving decides
        await MoveAsync(page, "/shop/orders", null, 0);
        Setting("""[{"key":"/docs","section":"Shop"}]""");
        Api.ClearReceivedCalls();
        Realtime.Push(SettingTopics.Global);

        _ = Api.DidNotReceiveWithAnyArgs().GetSettingsAsync(default, default);
        Structure(page).ShouldBe("/shop/orders,Billing[/docs,/billing/invoices],Shop[/shop/products]");
    }

    // a reload would replace the node the dialog edits: it waits until the dialog is closed
    [Fact]
    public async Task Another_administrators_save_waits_while_a_dialog_is_open()
    {
        var page = RenderPage();
        page.WaitForAssertion(() => Realtime.Invocations.ShouldContain((RealtimeHubMethods.Subscribe, SettingTopics.Global)));
        await ActAsync(page, "/docs", "nav-edit");
        _dialogs.WaitForElement("[data-testid='nav-link-dialog']");

        Setting("""[{"key":"/docs","section":"Billing"}]""");
        Api.ClearReceivedCalls();
        Realtime.Push(SettingTopics.Global);
        _ = Api.DidNotReceiveWithAnyArgs().GetSettingsAsync(default, default);
        Structure(page).ShouldBe(Defaults);

        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-testid='nav-link-cancel']").ClickAsync(new()));

        page.WaitForAssertion(() => Structure(page).ShouldBe("Billing[/docs,/billing/invoices],Shop[/shop/orders,/shop/products]"));
    }

    [Fact]
    public async Task Another_setting_saved_elsewhere_does_not_rebuild_the_tree()
    {
        var page = RenderPage();
        page.WaitForAssertion(() => Realtime.Invocations.ShouldContain((RealtimeHubMethods.Subscribe, SettingTopics.Global)));
        var before = NodeOf(page, "/docs");
        Api.ClearReceivedCalls();

        Realtime.Push(SettingTopics.Global);
        page.WaitForAssertion(() => Api.ReceivedWithAnyArgs(1).GetSettingsAsync(default, default));
        await page.InvokeAsync(() => Task.CompletedTask);

        NodeOf(page, "/docs").ShouldBeSameAs(before);
    }

    private async Task ChooseOpenModeAsync(NavOpenMode mode)
    {
        var select = _dialogs.FindComponent<MudSelect<NavOpenMode>>();
        await _dialogs.InvokeAsync(() => select.Instance.ValueChanged.InvokeAsync(mode));
    }

    [Fact]
    public async Task The_open_mode_of_a_contributed_link_shows_its_default_and_saves_a_choice()
    {
        var page = RenderPage();
        page.FindAll("[data-nav-item='/shop/orders'] [data-testid='nav-new-tab']").ShouldBeEmpty();

        await ActAsync(page, "/shop/orders", "nav-edit");
        _dialogs.WaitForElement("[data-testid='nav-link-open-mode']");
        _dialogs.Markup.ShouldContain("Default (in the layout)");
        await ChooseOpenModeAsync(NavOpenMode.Standalone);
        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-testid='nav-link-apply']").ClickAsync(new()));
        page.WaitForAssertion(() => page.Find("[data-nav-item='/shop/orders'] [data-testid='nav-new-tab']"));
        await SaveAsync(page);

        await SavedAsync(rows => rows.Single(r => r.Key == "/shop/orders").OpenMode == NavOpenMode.Standalone
            && rows.Single(r => r.Key == "/shop/products").OpenMode == NavOpenMode.Default);
    }

    [Fact]
    public async Task A_target_shows_its_providers_default()
    {
        _provider.OpenMode("7").Returns(NavOpenMode.Standalone);
        Setting("""[{"key":"report:7","title":"Sales","target":"report:7"}]""");
        var page = RenderPage();
        page.Find("[data-nav-item='report:7'] [data-testid='nav-new-tab']");

        await ActAsync(page, "report:7", "nav-edit");
        _dialogs.WaitForElement("[data-testid='nav-link-open-mode']");
        _dialogs.Markup.ShouldContain("Default (in a new tab)");
        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-testid='nav-link-cancel']").ClickAsync(new()));
    }

    [Fact]
    public async Task Another_site_in_the_layout_shows_the_framing_hint_and_saves_in_the_layout()
    {
        var page = RenderPage();

        var adding = page.InvokeAsync(() => page.Find("[data-testid='nav-add-link']").ClickAsync(new()));
        _dialogs.WaitForElement("input[data-testid='nav-link-href']");
        await _dialogs.InvokeAsync(() => _dialogs.Find("input[data-testid='nav-link-title']").InputAsync(new() { Value = "Grafana" }));
        await _dialogs.InvokeAsync(() => _dialogs.Find("input[data-testid='nav-link-href']").InputAsync(new() { Value = "https://grafana.example.com" }));
        // another site opens in a new tab by default: no frame, no hint
        _dialogs.WaitForAssertion(() => _dialogs.Markup.ShouldContain("Default (in a new tab)"));
        _dialogs.FindAll("[data-testid='nav-link-frame-hint']").ShouldBeEmpty();
        _dialogs.FindAll("[data-testid='nav-link-new-tab']").ShouldBeEmpty();
        await ChooseOpenModeAsync(NavOpenMode.InLayout);
        _dialogs.WaitForElement("[data-testid='nav-link-frame-hint']");
        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-testid='nav-link-apply']").ClickAsync(new()));
        await adding;
        page.WaitForAssertion(() => page.Find("[data-nav-item='link:1']"));
        await SaveAsync(page);

        await SavedAsync(rows => rows.Single(r => r.Key == "link:1").OpenMode == NavOpenMode.InLayout);
    }

    private sealed class More(List<CoworkeeNavItem> items) : INavigationContributor
    {
        public IEnumerable<CoworkeeNavItem> Items => items;
    }
}
