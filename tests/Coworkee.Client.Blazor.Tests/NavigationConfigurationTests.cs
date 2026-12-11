using Bunit;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Client.Blazor.Pages.Admin;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Settings;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

public sealed class NavigationConfigurationTests : ClientTestBase
{
    private readonly IRenderedComponent<MudDialogProvider> _dialogs;
    private readonly IRenderedComponent<MudPopoverProvider> _popovers;
    private readonly INavigationTargetProvider _provider = Substitute.For<INavigationTargetProvider>();

    public NavigationConfigurationTests()
    {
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

    private void Setting(string? json) =>
        Api.GetSettingsAsync(SettingScope.Global, default).ReturnsForAnyArgs([new SettingValueDto(NavigationSettings.Items, json, json is not null)]);

    private IRenderedComponent<NavigationConfiguration> RenderPage()
    {
        var page = Render<NavigationConfiguration>();
        page.WaitForAssertion(() => page.Find("[data-nav-item='/docs']"));
        return page;
    }

    private async Task ActAsync(IRenderedComponent<NavigationConfiguration> page, string item, string action)
    {
        await page.Find($"[data-nav-item='{item}'] [data-testid='nav-item-menu'] button").ClickAsync(new());
        _popovers.WaitForElement($"[data-testid='{action}']");
        await _popovers.InvokeAsync(() => _popovers.Find($"[data-testid='{action}']").ClickAsync(new()));
    }

    private async Task SectionActAsync(IRenderedComponent<NavigationConfiguration> page, string section, string action)
    {
        await page.Find($"[data-nav-section='{section}'] [data-testid='nav-section-menu'] button").ClickAsync(new());
        _popovers.WaitForElement($"[data-testid='{action}']");
        await _popovers.InvokeAsync(() => _popovers.Find($"[data-testid='{action}']").ClickAsync(new()));
    }

    private Task SaveAsync(IRenderedComponent<NavigationConfiguration> page) => page.Find("[data-testid='nav-save']").ClickAsync(new());

    private Task SavedAsync(Func<List<NavItemSetting>, bool> check) =>
        Api.Received(1).SetSettingsAsync(SettingScope.Global, Arg.Is<IReadOnlyDictionary<string, string?>>(v => check(NavigationItems.Parse(v[NavigationSettings.Items]).ToList())), Arg.Any<CancellationToken>());

    [Fact]
    public void Lists_every_contributed_link_in_its_section()
    {
        var page = RenderPage();

        page.Find("[data-nav-zone='top'] [data-nav-item='/docs']");
        page.FindAll("[data-nav-zone='section:Shop'] [data-nav-item]").Select(e => e.GetAttribute("data-nav-item")).ShouldBe(["/shop/orders", "/shop/products"]);
        page.Find("[data-nav-zone='section:Billing'] [data-nav-item='/billing/invoices']");
        // hidden in code: not configurable
        page.FindAll("[data-nav-item='/secret']").ShouldBeEmpty();
        page.Find("[data-nav-zone='hidden']");
    }

    [Fact]
    public async Task Moving_a_link_to_another_section_saves_it()
    {
        var page = RenderPage();

        await ActAsync(page, "/shop/orders", "nav-place-section:Billing");
        var drop = page.FindComponent<MudDropContainer<NavEntry>>().Instance.ItemDropped;
        var docs = page.FindComponent<MudDropContainer<NavEntry>>().Instance.Items!.Single(e => e.Key == "/docs");
        await page.InvokeAsync(() => drop.InvokeAsync(new MudItemDropInfo<NavEntry>(docs, "section:Shop", 0)));
        await ActAsync(page, "/shop/products", "nav-place-hidden");

        page.WaitForAssertion(() => page.Find("[data-nav-zone='section:Billing'] [data-nav-item='/shop/orders']"));
        page.Find("[data-nav-zone='hidden'] [data-nav-item='/shop/products']");
        page.FindAll("[data-nav-zone='section:Shop'] [data-nav-item]")[0].GetAttribute("data-nav-item").ShouldBe("/docs");
        await SaveAsync(page);

        await SavedAsync(rows =>
            rows.Single(r => r.Key == "/shop/orders").Section == "Billing"
            && rows.Single(r => r.Key == "/docs").Section == "Shop"
            && rows.Single(r => r.Key == "/shop/products").Hidden
            && rows.Single(r => r.Key == "/shop/products").Section == "Shop"
            && rows.FindIndex(r => r.Key == "/docs") < rows.FindIndex(r => r.Key == "/shop/products"));
    }

    // the icon goes through the picker's value: its popover is MudEx's, not what is tested here
    private async Task EditInDialogAsync(Task editing, string title, string icon)
    {
        _dialogs.WaitForElement("input[data-testid='nav-link-title']");
        await _dialogs.InvokeAsync(() => _dialogs.Find("input[data-testid='nav-link-title']").InputAsync(new() { Value = title }));
        var picker = _dialogs.FindComponent<MudBlazor.Extensions.Components.MudExIconPicker>();
        await _dialogs.InvokeAsync(() => picker.Instance.ValueChanged.InvokeAsync(icon));
        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-testid='nav-link-apply']").ClickAsync(new()));
        await editing;
    }

    [Fact]
    public async Task Rename_and_icon_save()
    {
        var page = RenderPage();

        var editing = page.InvokeAsync(() => ActAsync(page, "/shop/orders", "nav-edit"));
        _dialogs.WaitForElement("input[data-testid='nav-link-title']");
        // a contributed link keeps its address
        _dialogs.FindAll("input[data-testid='nav-link-href']").ShouldBeEmpty();
        await EditInDialogAsync(editing, "Bestellungen", Icons.Material.Outlined.Help);
        page.WaitForAssertion(() => page.Find("[data-nav-item='/shop/orders']").TextContent.ShouldContain("Bestellungen"));

        await EditInDialogAsync(page.InvokeAsync(() => SectionActAsync(page, "Shop", "nav-section-edit")), "Store", Icons.Material.Outlined.Store);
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

        var editing = page.InvokeAsync(() => ActAsync(page, "/docs", "nav-access"));
        _dialogs.WaitForElement("[data-testid='visible-for-dialog'] [data-picker-permission='Mail.A'] input");
        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-testid='visible-for-dialog'] [data-picker-permission='Mail.A'] input").ChangeAsync(new() { Value = true }));
        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-testid='visible-for-apply']").ClickAsync(new()));
        await editing;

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
        var editing = page.InvokeAsync(() => ActAsync(page, "/shop/products", "nav-access"));
        _dialogs.WaitForElement("[data-testid='visible-for-apply']");
        _dialogs.Find("[data-testid='visible-for-dialog']").TextContent.ShouldContain("Mine");
        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-testid='visible-for-apply']").ClickAsync(new()));
        await editing;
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
        page.Find("[data-nav-zone='section:Shop'] [data-nav-item='report:7']");

        var editing = page.InvokeAsync(() => ActAsync(page, "report:7", "nav-access"));
        _dialogs.WaitForElement("[data-testid='visible-for-inherited']");
        _dialogs.Find("[data-testid='visible-for-inherited']").TextContent.ShouldContain("Group X");
        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-testid='visible-for-cancel']").ClickAsync(new()));
        await editing;

        // a contributed link: what its code needs
        editing = page.InvokeAsync(() => ActAsync(page, "/shop/orders", "nav-access"));
        _dialogs.WaitForElement("[data-testid='visible-for-inherited']");
        _dialogs.Find("[data-testid='visible-for-inherited']").TextContent.ShouldContain("Shop.Orders");
        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-testid='visible-for-cancel']").ClickAsync(new()));
        await editing;
    }

    [Fact]
    public async Task New_section_nested_under_another()
    {
        var page = RenderPage();

        var adding = page.InvokeAsync(() => page.Find("[data-testid='nav-add-section']").ClickAsync(new()));
        _dialogs.WaitForElement("input[data-testid='nav-link-title']");
        await _dialogs.InvokeAsync(() => _dialogs.Find("input[data-testid='nav-link-title']").InputAsync(new() { Value = "Insights" }));
        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-testid='nav-link-apply']").ClickAsync(new()));
        await adding;
        page.WaitForAssertion(() => page.Find("[data-nav-zone='section:Insights']"));

        await SectionActAsync(page, "Insights", "nav-nest-Shop");
        page.WaitForAssertion(() => page.Find("[data-nav-zone='section:Shop/Insights']"));
        page.FindAll("[data-nav-zone='section:Insights']").ShouldBeEmpty();
        await ActAsync(page, "/docs", "nav-place-section:Shop/Insights");
        page.WaitForAssertion(() => page.Find("[data-nav-zone='section:Shop/Insights'] [data-nav-item='/docs']"));
        await SaveAsync(page);

        await SavedAsync(rows =>
            rows.Any(r => r.Key == null && r.Section == "Shop/Insights")
            && rows.FindIndex(r => r.Key == null && r.Section == "Shop") < rows.FindIndex(r => r.Key == null && r.Section == "Shop/Insights")
            && rows.Single(r => r.Key == "/docs").Section == "Shop/Insights");
    }

    [Fact]
    public async Task Delete_section_only_when_empty()
    {
        var page = RenderPage();

        await page.Find("[data-nav-section='Billing'] [data-testid='nav-section-menu'] button").ClickAsync(new());
        _popovers.WaitForElement("[data-testid='nav-section-delete']");
        _popovers.Find("[data-testid='nav-section-delete']").ClassList.ShouldContain("mud-disabled");
        await page.Find("[data-nav-section='Billing'] [data-testid='nav-section-menu'] button").ClickAsync(new());

        await ActAsync(page, "/billing/invoices", "nav-place-section:Shop");
        await SectionActAsync(page, "Billing", "nav-section-delete");

        page.WaitForAssertion(() => page.FindAll("[data-nav-zone='section:Billing']").ShouldBeEmpty());
        await SaveAsync(page);
        await SavedAsync(rows => rows.All(r => r.Section != "Billing") && rows.Single(r => r.Key == "/billing/invoices").Section == "Shop");
    }

    [Fact]
    public async Task Missing_report_entry_marked_and_removable()
    {
        Setting("""[{"key":"report:9","target":"report:9","section":"Shop","title":"Gone"}]""");
        var page = RenderPage();
        // not offered to the administrator: gone, or a report they cannot see
        page.Find("[data-nav-item='report:9'] [data-testid='nav-missing']").GetAttribute("aria-label").ShouldNotBeNullOrEmpty();
        page.FindAll("[data-nav-item='report:7']").ShouldBeEmpty();

        // it can still be moved; kept until removed
        await ActAsync(page, "report:9", "nav-place-top");
        page.WaitForAssertion(() => page.Find("[data-nav-zone='top'] [data-nav-item='report:9']"));
        await SaveAsync(page);
        await SavedAsync(rows => rows.Single(r => r.Key == "report:9").Section == null);

        await page.Find("[data-nav-item='report:9'] [data-testid='nav-item-menu'] button").ClickAsync(new());
        _popovers.WaitForElement("[data-testid='nav-remove']");
        _popovers.Find("[data-testid='nav-access']");
        await _popovers.InvokeAsync(() => _popovers.Find("[data-testid='nav-remove']").ClickAsync(new()));
        page.WaitForAssertion(() => page.FindAll("[data-nav-item='report:9']").ShouldBeEmpty());
        Api.ClearReceivedCalls();
        await SaveAsync(page);

        // nothing else changed: the default navigation is saved as none
        await Api.Received(1).SetSettingsAsync(SettingScope.Global, Arg.Is<IReadOnlyDictionary<string, string?>>(v => v[NavigationSettings.Items] == null), Arg.Any<CancellationToken>());
    }

    private static string[] SectionZones(IRenderedComponent<NavigationConfiguration> page) =>
        [.. page.FindAll("[data-nav-zone^='section:']").Select(e => e.GetAttribute("data-nav-zone")!)];

    private async Task AddSectionAsync(IRenderedComponent<NavigationConfiguration> page, string title)
    {
        var adding = page.InvokeAsync(() => page.Find("[data-testid='nav-add-section']").ClickAsync(new()));
        _dialogs.WaitForElement("input[data-testid='nav-link-title']");
        await _dialogs.InvokeAsync(() => _dialogs.Find("input[data-testid='nav-link-title']").InputAsync(new() { Value = title }));
        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-testid='nav-link-apply']").ClickAsync(new()));
        await adding;
    }

    // what the last save sent, fed back as the setting the page loads next
    private string? LastSaved() =>
        ((IReadOnlyDictionary<string, string?>)Api.ReceivedCalls().Last(c => c.GetMethodInfo().Name == nameof(Api.SetSettingsAsync)).GetArguments()[1]!)[NavigationSettings.Items];

    [Fact]
    public async Task A_section_name_without_letters_is_rejected()
    {
        var page = RenderPage();
        var before = SectionZones(page);

        await AddSectionAsync(page, " / ");

        SectionZones(page).ShouldBe(before);
    }

    [Fact]
    public async Task Hidden_links_move_to_the_parent_when_their_section_is_deleted()
    {
        var page = RenderPage();
        await AddSectionAsync(page, "Insights");
        await SectionActAsync(page, "Insights", "nav-nest-Shop");
        await ActAsync(page, "/docs", "nav-place-section:Shop/Insights");
        await ActAsync(page, "/docs", "nav-place-hidden");

        // a hidden link does not keep its section from being deleted
        await SectionActAsync(page, "Shop/Insights", "nav-section-delete");
        page.WaitForAssertion(() => page.FindAll("[data-nav-zone='section:Shop/Insights']").ShouldBeEmpty());
        await SaveAsync(page);

        await SavedAsync(rows => rows.Single(r => r.Key == "/docs").Section == "Shop" && rows.Single(r => r.Key == "/docs").Hidden);
    }

    [Fact]
    public async Task Sections_move_up_and_down_with_their_sub_sections()
    {
        var page = RenderPage();
        SectionZones(page).ShouldBe(["section:Billing", "section:Shop"]);
        await AddSectionAsync(page, "Insights");
        await SectionActAsync(page, "Insights", "nav-nest-Shop");

        await SectionActAsync(page, "Shop", "nav-section-up");
        page.WaitForAssertion(() => SectionZones(page).ShouldBe(["section:Shop", "section:Shop/Insights", "section:Billing"]));
        await SectionActAsync(page, "Shop", "nav-section-down");
        page.WaitForAssertion(() => SectionZones(page).ShouldBe(["section:Billing", "section:Shop", "section:Shop/Insights"]));
        await SectionActAsync(page, "Shop", "nav-section-up");
        await SaveAsync(page);

        await SavedAsync(rows => rows.Where(r => r.Key == null).Select(r => r.Section).SequenceEqual(new[] { "Shop", "Shop/Insights", "Billing" }));
    }

    [Fact]
    public async Task A_deleted_code_section_stays_gone_after_saving_and_loading_again()
    {
        var page = RenderPage();
        await ActAsync(page, "/billing/invoices", "nav-place-section:Shop");
        await SectionActAsync(page, "Billing", "nav-section-delete");
        await SaveAsync(page);

        Setting(LastSaved());
        var reloaded = RenderPage();

        reloaded.FindAll("[data-nav-zone='section:Billing']").ShouldBeEmpty();
        reloaded.Find("[data-nav-zone='section:Shop'] [data-nav-item='/billing/invoices']");
    }

    [Fact]
    public async Task A_nested_code_section_lives_only_at_its_new_path_after_loading_again()
    {
        var page = RenderPage();
        await SectionActAsync(page, "Billing", "nav-nest-Shop");
        page.WaitForAssertion(() => page.Find("[data-nav-zone='section:Shop/Billing'] [data-nav-item='/billing/invoices']"));
        await SaveAsync(page);

        Setting(LastSaved());
        var reloaded = RenderPage();

        reloaded.FindAll("[data-nav-zone='section:Billing']").ShouldBeEmpty();
        reloaded.Find("[data-nav-zone='section:Shop/Billing'] [data-nav-item='/billing/invoices']");
    }

    [Fact]
    public async Task Add_entry_and_add_link_add_own_entries_to_the_top_level()
    {
        var page = RenderPage();

        await page.Find("[data-testid='nav-add-entry'] button").ClickAsync(new());
        _popovers.WaitForElement("[data-testid='nav-pick-report:7']");
        await _popovers.InvokeAsync(() => _popovers.Find("[data-testid='nav-pick-report:7']").ClickAsync(new()));
        page.WaitForAssertion(() => page.Find("[data-nav-zone='top'] [data-nav-item='report:7']"));

        var adding = page.InvokeAsync(() => page.Find("[data-testid='nav-add-link']").ClickAsync(new()));
        _dialogs.WaitForElement("input[data-testid='nav-link-href']");
        await _dialogs.InvokeAsync(() => _dialogs.Find("input[data-testid='nav-link-title']").InputAsync(new() { Value = "Help" }));
        await _dialogs.InvokeAsync(() => _dialogs.Find("input[data-testid='nav-link-href']").InputAsync(new() { Value = "https://example.com" }));
        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-testid='nav-link-apply']").ClickAsync(new()));
        await adding;
        page.WaitForAssertion(() => page.Find("[data-nav-zone='top'] [data-nav-item='link:1']"));
        await SaveAsync(page);

        await SavedAsync(rows =>
            rows.Single(r => r.Key == "report:7").Target == "report:7" && rows.Single(r => r.Key == "report:7").Section == null
            && rows.Single(r => r.Key == "link:1").Href == "https://example.com" && rows.Single(r => r.Key == "link:1").Title == "Help");
    }

    [Fact]
    public async Task Reset_saves_an_empty_setting()
    {
        Setting("""[{"key":"/shop/orders","section":"Billing","title":"X"}]""");
        var page = RenderPage();
        page.Find("[data-nav-zone='section:Billing'] [data-nav-item='/shop/orders']");

        await page.Find("[data-testid='nav-reset']").ClickAsync(new());
        page.WaitForAssertion(() => page.Find("[data-nav-zone='section:Shop'] [data-nav-item='/shop/orders']"));
        await SaveAsync(page);

        await Api.Received(1).SetSettingsAsync(SettingScope.Global, Arg.Is<IReadOnlyDictionary<string, string?>>(v => v[NavigationSettings.Items] == null), Arg.Any<CancellationToken>());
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

        var editing = page.InvokeAsync(() => ActAsync(page, "/shop/orders", "nav-edit"));
        _dialogs.WaitForElement("[data-testid='nav-link-open-mode']");
        _dialogs.Markup.ShouldContain("Default (in the layout)");
        await ChooseOpenModeAsync(NavOpenMode.Standalone);
        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-testid='nav-link-apply']").ClickAsync(new()));
        await editing;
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

        var editing = page.InvokeAsync(() => ActAsync(page, "report:7", "nav-edit"));
        _dialogs.WaitForElement("[data-testid='nav-link-open-mode']");
        _dialogs.Markup.ShouldContain("Default (in a new tab)");
        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-testid='nav-link-cancel']").ClickAsync(new()));
        await editing;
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
}
