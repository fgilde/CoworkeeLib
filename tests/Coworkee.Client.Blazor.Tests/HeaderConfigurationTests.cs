using Bunit;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Client.Blazor.Pages.Admin;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts.Ai;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Settings;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using MudBlazor.Extensions.Components;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

public sealed class HeaderConfigurationTests : ClientTestBase
{
    private readonly IRenderedComponent<MudDialogProvider> _dialogs;
    private readonly IRenderedComponent<MudPopoverProvider> _popovers;
    private readonly INavigationTargetProvider _provider = Substitute.For<INavigationTargetProvider>();

    public HeaderConfigurationTests()
    {
        Services.AddSingleton<IAppBarContributor>(new Bar());
        AddAuthorization().SetAuthorized("Ada");
        // no targets until a test gives it some: the button to add a report is not there
        _provider.Kind.Returns("report");
        _provider.Label.Returns("Reports");
        _provider.Icon.Returns(Icons.Material.Outlined.Assessment);
        _provider.PickableAsync(Arg.Any<CancellationToken>()).Returns((IReadOnlyList<NavigationTarget>)[]);
        Services.AddSingleton(_provider);
        Api.GetSettingsAsync(SettingScope.Global, default).ReturnsForAnyArgs(
        [
            new SettingValueDto(HeaderSettings.Items, """[{"id":"about","placement":"Bar"},{"id":"search","placement":"Bar"}]""", true),
            new SettingValueDto(AiSettingNames.Display, null, false),
        ]);
        _popovers = Render<MudPopoverProvider>();
        Render<MudSnackbarProvider>();
        _dialogs = Render<MudDialogProvider>();
    }

    private static AngleSharp.Dom.IElement Row(IRenderedComponent<HeaderConfiguration> page, string item) =>
        page.Find($"[data-header-item='{item}'], [data-header-zone='{item}']").Closest(".mud-ex-tree-edit-node")!;

    private static AngleSharp.Dom.IElement Menu(IRenderedComponent<HeaderConfiguration> page, string item) =>
        Row(page, item).QuerySelector(".mud-ex-tree-edit-node-menu button")!;

    private static MudExTreeEdit<HeaderNode> Tree(IRenderedComponent<HeaderConfiguration> page) => page.FindComponent<MudExTreeEdit<HeaderNode>>().Instance;

    private static HeaderNode NodeOf(IRenderedComponent<HeaderConfiguration> page, string item) =>
        Tree(page).Items.SelectMany(z => z.Children!.Prepend(z)).Single(n => n.Item?.Id == item || (n.Item is null && n.Placement.ToString() == item));

    // the editor's own menu entries (Delete, Move up, ...) by their text
    private AngleSharp.Dom.IElement MenuItem(string text) => _popovers.FindAll(".mud-menu-item").First(i => i.TextContent.Contains(text, StringComparison.Ordinal));

    // the actions of an item sit in its menu
    private async Task ActAsync(IRenderedComponent<HeaderConfiguration> page, string item, string action)
    {
        await Menu(page, $"{item}").ClickAsync(new());
        _popovers.WaitForElement($"[data-testid='{action}']");
        await _popovers.InvokeAsync(() => _popovers.Find($"[data-testid='{action}']").ClickAsync(new()));
    }

    private static AngleSharp.Dom.IElement Toggle(IRenderedComponent<HeaderConfiguration> page, string group, string position) =>
        page.FindAll($"[data-testid='{group}'] button").First(b => b.QuerySelector($"[data-position='{position}']") is not null);

    [Fact]
    public void Save_discard_and_reset_stay_in_view_at_the_bottom()
    {
        var page = Render<HeaderConfiguration>();

        page.WaitForAssertion(() => page.Find(".cw-sticky-actions[role='toolbar']").QuerySelectorAll("[data-testid]")
            .Select(b => b.GetAttribute("data-testid")).ShouldBe(["header-reset", "header-discard", "header-save"]));
    }

    [Fact]
    public async Task The_administrator_orders_places_and_hides_the_items_and_picks_where_the_assistant_shows()
    {
        var page = Render<HeaderConfiguration>();
        page.WaitForAssertion(() => page.FindAll("[data-header-item]").Count.ShouldBe(HeaderItems.BuiltIn.Count + 1));
        page.FindAll("[data-header-item]")[0].GetAttribute("data-header-item").ShouldBe(HeaderItems.About);
        // the account menu cannot leave the bars
        await Menu(page, $"{HeaderItems.User}").ClickAsync(new());
        _popovers.WaitForElement(".mud-menu-item");
        _popovers.FindAll("[data-testid='header-place-Hidden']").ShouldBeEmpty();
        _popovers.FindAll("[data-testid='header-place-Overflow']").ShouldBeEmpty();
        _popovers.FindAll("[data-testid='header-access']").ShouldBeEmpty();
        await Menu(page, $"{HeaderItems.User}").ClickAsync(new());

        await Row(page, HeaderItems.Search).KeyDownAsync(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "ArrowUp", CtrlKey = true });
        await ActAsync(page, HeaderItems.RightToLeft, "header-place-Hidden");
        await ActAsync(page, HeaderItems.Theme, "header-place-Overflow");
        await page.Find($"[data-display='{AssistantDisplay.AppBar}']").ClickAsync(new());
        await page.Find("[data-testid='header-save']").ClickAsync(new());

        await Api.Received(1).SetSettingsAsync(SettingScope.Global, Arg.Is<IReadOnlyDictionary<string, string?>>(v =>
            v[AiSettingNames.Display] == AssistantDisplay.AppBar
            && HeaderItems.Parse(v[HeaderSettings.Items]).Take(2).Select(i => i.Id).SequenceEqual(new[] { HeaderItems.Search, HeaderItems.About })
            && HeaderItems.Parse(v[HeaderSettings.Items]).Single(i => i.Id == HeaderItems.RightToLeft).Placement == HeaderPlacement.Hidden
            && HeaderItems.Parse(v[HeaderSettings.Items]).Single(i => i.Id == HeaderItems.Theme).Placement == HeaderPlacement.Overflow), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Dragging_orders_the_items_and_dropping_on_an_area_places_them_there_except_the_account_menu()
    {
        var page = Render<HeaderConfiguration>();
        page.WaitForAssertion(() => page.FindAll("[data-header-item]").Count.ShouldBe(HeaderItems.BuiltIn.Count + 1));
        Task<bool> Drop(string id, HeaderPlacement zone, int index) => page.InvokeAsync(() => Tree(page).MoveAsync(NodeOf(page, id), NodeOf(page, zone.ToString()), index));

        (await Drop(HeaderItems.Search, HeaderPlacement.Overflow, 0)).ShouldBeTrue();
        (await Drop(HeaderItems.RightToLeft, HeaderPlacement.Bar, 0)).ShouldBeTrue();
        (await Drop(HeaderItems.Theme, HeaderPlacement.Hidden, 0)).ShouldBeTrue();
        (await Drop(HeaderItems.User, HeaderPlacement.Hidden, 0)).ShouldBeFalse();
        // an item is no area: nothing goes into it, and nothing to the top level
        (await page.InvokeAsync(() => Tree(page).MoveAsync(NodeOf(page, HeaderItems.About), null!, 0))).ShouldBeFalse();

        page.WaitForAssertion(() => page.FindAll("[data-header-item]")[0].GetAttribute("data-header-item").ShouldBe(HeaderItems.RightToLeft));
        page.FindAll($"[data-header-item][data-placement='{HeaderPlacement.Overflow}']")[0].GetAttribute("data-header-item").ShouldBe(HeaderItems.Search);
        page.Find($"[data-header-item='{HeaderItems.Search}']").GetAttribute("data-placement").ShouldBe(nameof(HeaderPlacement.Overflow));
        page.Find($"[data-header-item='{HeaderItems.User}']").GetAttribute("data-placement").ShouldBe(nameof(HeaderPlacement.Bar));
        await page.Find("[data-testid='header-save']").ClickAsync(new());

        await Api.Received(1).SetSettingsAsync(SettingScope.Global, Arg.Is<IReadOnlyDictionary<string, string?>>(v =>
            HeaderItems.Parse(v[HeaderSettings.Items]).Take(2).Select(i => i.Id).SequenceEqual(new[] { HeaderItems.RightToLeft, HeaderItems.About })
            && HeaderItems.Parse(v[HeaderSettings.Items]).Single(i => i.Id == HeaderItems.Search).Placement == HeaderPlacement.Overflow
            && HeaderItems.Parse(v[HeaderSettings.Items]).Single(i => i.Id == HeaderItems.Theme).Placement == HeaderPlacement.Hidden
            && HeaderItems.Parse(v[HeaderSettings.Items]).Single(i => i.Id == HeaderItems.User).Placement == HeaderPlacement.Bar), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task An_item_can_be_limited_to_users_with_permissions()
    {
        Api.GetPermissionDefinitionsAsync(Arg.Any<CancellationToken>()).Returns(
            [new PermissionGroupDto("Mail", "Mail", [new PermissionDto("Mail.A", "A", []), new PermissionDto("Mail.B", "B", [])])]);
        var page = Render<HeaderConfiguration>();
        page.WaitForAssertion(() => page.Find($"[data-header-item='{HeaderItems.About}']"));
        page.FindAll($"[data-header-item='{HeaderItems.About}'] [data-testid='header-access-badge']").ShouldBeEmpty();

        // the permissions are chosen in a side sheet, not below the list
        await Menu(page, $"{HeaderItems.About}").ClickAsync(new());
        _popovers.WaitForElement("[data-testid='header-access']");
        var editing = _popovers.InvokeAsync(() => _popovers.Find("[data-testid='header-access']").ClickAsync(new()));
        _dialogs.WaitForElement("[data-testid='visible-for-dialog'] [data-picker-permission='Mail.A'] input");
        // found and used on the renderer's thread, so no render of the sheet comes in between
        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-testid='visible-for-dialog'] [data-picker-permission='Mail.A'] input").ChangeAsync(new() { Value = true }));
        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-testid='visible-for-dialog'] [data-picker-permission='Mail.B'] input").ChangeAsync(new() { Value = true }));
        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-testid='visible-for-dialog'] [data-match='All']").ClickAsync(new()));
        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-testid='visible-for-apply']").ClickAsync(new()));
        await editing;

        // the lock shows the restriction at once
        page.WaitForAssertion(() => page.Find($"[data-header-item='{HeaderItems.About}'] [data-testid='header-access-badge']"));
        page.FindAll("[data-testid='header-access-panel']").ShouldBeEmpty();
        await page.Find("[data-testid='header-save']").ClickAsync(new());

        await Api.Received(1).SetSettingsAsync(SettingScope.Global, Arg.Is<IReadOnlyDictionary<string, string?>>(v =>
            HeaderItems.Parse(v[HeaderSettings.Items]).Single(i => i.Id == HeaderItems.About).Permissions!.SequenceEqual(new[] { "Mail.A", "Mail.B" })
            && HeaderItems.Parse(v[HeaderSettings.Items]).Single(i => i.Id == HeaderItems.About).Match == PermissionMatch.All
            && HeaderItems.Parse(v[HeaderSettings.Items]).Single(i => i.Id == HeaderItems.Search).Permissions == null), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Edited_rules_drop_groups_that_no_longer_exist_and_an_emptied_rule_is_no_rule_while_untouched_rules_stay()
    {
        Guid alive = Guid.CreateVersion7(), gone = Guid.CreateVersion7();
        Api.GetSettingsAsync(SettingScope.Global, default).ReturnsForAnyArgs(
        [
            new SettingValueDto(HeaderSettings.Items, $$"""[{"id":"about","placement":"Bar","groups":["{{alive}}","{{gone}}"]},{"id":"search","placement":"Bar","groups":["{{gone}}"]}]""", true),
            new SettingValueDto(AiSettingNames.Display, null, false),
        ]);
        Api.GetGroupsAsync(Arg.Any<Coworkee.Contracts.PageRequest>(), Arg.Any<CancellationToken>()).Returns(
            new Coworkee.Contracts.PagedResult<GroupDto>([new GroupDto(alive, "A", null, [], [])], 1, 1, 200));
        var page = Render<HeaderConfiguration>();
        page.WaitForAssertion(() => page.Find($"[data-header-item='{HeaderItems.About}'] [data-testid='header-access-badge']"));
        page.Find($"[data-header-item='{HeaderItems.Search}'] [data-testid='header-access-badge']");
        page.Find($"[data-header-item='{HeaderItems.About}'] [data-testid='header-access-groups']").TextContent.ShouldContain("A +1");

        // the search rule is opened and saved unchanged; the about rule is not touched
        await Menu(page, $"{HeaderItems.Search}").ClickAsync(new());
        _popovers.WaitForElement("[data-testid='header-access']");
        var editing = _popovers.InvokeAsync(() => _popovers.Find("[data-testid='header-access']").ClickAsync(new()));
        _dialogs.WaitForElement("[data-testid='visible-for-apply']");
        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-testid='visible-for-apply']").ClickAsync(new()));
        await editing;
        await page.Find("[data-testid='header-save']").ClickAsync(new());

        await Api.Received(1).SetSettingsAsync(SettingScope.Global, Arg.Is<IReadOnlyDictionary<string, string?>>(v =>
            HeaderItems.Parse(v[HeaderSettings.Items]).Single(i => i.Id == HeaderItems.About).Groups!.SequenceEqual(new[] { alive, gone })
            && HeaderItems.Parse(v[HeaderSettings.Items]).Single(i => i.Id == HeaderItems.Search).Groups == null), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task The_bars_get_their_edges_and_a_second_bar_its_own_areas_shown_in_the_preview()
    {
        var page = Render<HeaderConfiguration>();
        page.WaitForAssertion(() => page.Find("[data-testid='header-position']"));
        page.FindAll($"[data-header-zone='{HeaderPlacement.SecondBar}']").ShouldBeEmpty();

        await Toggle(page, "header-position", "Right").ClickAsync(new());
        await page.Find("[data-testid='header-second'] input").ChangeAsync(new() { Value = true });
        page.WaitForAssertion(() => page.Find("[data-testid='header-second-position']"));
        // the second bar cannot take the first bar's edge
        page.FindAll("[data-testid='header-second-position'] [data-position='Right']").ShouldBeEmpty();
        await Toggle(page, "header-second-position", "Top").ClickAsync(new());
        await ActAsync(page, HeaderItems.About, "header-place-SecondBar");
        await ActAsync(page, HeaderItems.User, "header-place-SecondBar");

        page.WaitForAssertion(() => page.Find($"[data-header-item='{HeaderItems.About}'][data-placement='{HeaderPlacement.SecondBar}']"));
        page.Find("[data-preview-bar='0']").GetAttribute("data-position").ShouldBe("Right");
        page.Find("[data-preview-bar='1']").GetAttribute("data-position").ShouldBe("Top");
        await page.Find("[data-testid='header-save']").ClickAsync(new());

        await Api.Received(1).SetSettingsAsync(SettingScope.Global, Arg.Is<IReadOnlyDictionary<string, string?>>(v =>
            v[HeaderSettings.Position] == "Right" && v[HeaderSettings.SecondPosition] == "Top"
            && HeaderItems.Parse(v[HeaderSettings.Items]).Single(i => i.Id == HeaderItems.About).Placement == HeaderPlacement.SecondBar
            && HeaderItems.Parse(v[HeaderSettings.Items]).Single(i => i.Id == HeaderItems.User).Placement == HeaderPlacement.SecondBar), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Without_the_ai_module_there_is_no_assistant_display_and_saving_leaves_its_setting_out()
    {
        // without the AI module the setting Ai.Display is not defined; writing it was refused and the header could not be saved
        Api.GetSettingsAsync(SettingScope.Global, default).ReturnsForAnyArgs(
        [
            new SettingValueDto(HeaderSettings.Items, """[{"id":"about","placement":"Bar"}]""", true),
        ]);
        var page = Render<HeaderConfiguration>();
        page.WaitForAssertion(() => page.Find($"[data-header-item='{HeaderItems.About}']"));

        page.FindAll("[data-testid='assistant-display']").ShouldBeEmpty();
        await page.Find("[data-testid='header-save']").ClickAsync(new());

        await Api.Received(1).SetSettingsAsync(SettingScope.Global, Arg.Is<IReadOnlyDictionary<string, string?>>(v =>
            !v.ContainsKey(AiSettingNames.Display) && v.ContainsKey(HeaderSettings.Items)), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Switching_the_second_bar_off_gives_its_items_back_to_the_first_one()
    {
        Api.GetSettingsAsync(SettingScope.Global, default).ReturnsForAnyArgs(
        [
            new SettingValueDto(HeaderSettings.Items, """[{"id":"about","placement":"SecondBar"},{"id":"rtl","placement":"SecondOverflow"}]""", true),
            new SettingValueDto(HeaderSettings.SecondPosition, "Left", true),
        ]);
        var page = Render<HeaderConfiguration>();
        page.WaitForAssertion(() => page.Find($"[data-header-item='{HeaderItems.About}'][data-placement='{HeaderPlacement.SecondBar}']"));

        await page.Find("[data-testid='header-second'] input").ChangeAsync(new() { Value = false });
        await page.Find("[data-testid='header-save']").ClickAsync(new());

        page.Find($"[data-header-item='{HeaderItems.About}']").GetAttribute("data-placement").ShouldBe(nameof(HeaderPlacement.Bar));
        page.Find($"[data-header-item='{HeaderItems.RightToLeft}']").GetAttribute("data-placement").ShouldBe(nameof(HeaderPlacement.Overflow));
        await Api.Received(1).SetSettingsAsync(SettingScope.Global, Arg.Is<IReadOnlyDictionary<string, string?>>(v =>
            v[HeaderSettings.SecondPosition] == null && v[HeaderSettings.Position] == null), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_spacer_is_added_to_the_first_bar_saved_with_the_items_and_removed_instead_of_hidden()
    {
        var page = Render<HeaderConfiguration>();
        page.WaitForAssertion(() => page.FindAll("[data-header-item]").Count.ShouldBe(HeaderItems.BuiltIn.Count + 1));

        await page.Find("[data-testid='header-add-spacer']").ClickAsync(new());
        await page.Find("[data-testid='header-add-spacer']").ClickAsync(new());

        page.WaitForAssertion(() => page.FindAll("[data-header-item^='spacer']").Select(e => e.GetAttribute("data-placement")).ShouldBe(["Bar", "Bar"]));
        page.FindAll("[data-preview-spacer]").Count.ShouldBe(2);
        await Menu(page, "spacer-2").ClickAsync(new());
        _popovers.WaitForElement(".mud-menu-item");
        _popovers.FindAll("[data-testid='header-place-Hidden']").ShouldBeEmpty();
        await _popovers.InvokeAsync(() => MenuItem("Delete").ClickAsync(new()));
        page.WaitForAssertion(() => page.FindAll("[data-header-item^='spacer']").Count.ShouldBe(1));
        await page.Find("[data-testid='header-save']").ClickAsync(new());

        await Api.Received(1).SetSettingsAsync(SettingScope.Global, Arg.Is<IReadOnlyDictionary<string, string?>>(v =>
            HeaderItems.Parse(v[HeaderSettings.Items])[0].Id == "spacer" && HeaderItems.Parse(v[HeaderSettings.Items])[0].Placement == HeaderPlacement.Bar), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Reset_goes_back_to_the_default_header()
    {
        var page = Render<HeaderConfiguration>();
        page.WaitForAssertion(() => page.Find("[data-testid='header-reset']"));

        var resetting = page.InvokeAsync(() => page.Find("[data-testid='header-reset']").ClickAsync(new()));
        _dialogs.WaitForAssertion(() => _dialogs.Markup.ShouldContain("Replace the header with the defaults?"));
        await ConfirmAsync("Reset");
        await resetting;

        page.WaitForAssertion(() => page.FindAll("[data-header-item]")[0].GetAttribute("data-header-item").ShouldBe(HeaderItems.Search));
        page.FindAll("[data-header-item]")[1].GetAttribute("data-header-item").ShouldBe("groups");
    }

    [Fact]
    public async Task Reset_cancelled_keeps_the_header()
    {
        var page = Render<HeaderConfiguration>();
        page.WaitForAssertion(() => page.Find("[data-testid='header-reset']"));
        var before = page.FindAll("[data-header-item]").Select(i => i.GetAttribute("data-header-item")).ToList();
        before[0].ShouldNotBe(HeaderItems.Search);

        var resetting = page.InvokeAsync(() => page.Find("[data-testid='header-reset']").ClickAsync(new()));
        await ConfirmAsync("Cancel");
        await resetting;

        page.FindAll("[data-header-item]").Select(i => i.GetAttribute("data-header-item")).ShouldBe(before);
    }

    [Fact]
    public async Task Add_link_adds_an_own_item_to_the_bar()
    {
        var page = Render<HeaderConfiguration>();
        page.WaitForAssertion(() => page.Find("[data-testid='header-add-link']"));
        // without a provider there is nothing to pick a report from
        page.FindAll("[data-testid='header-add-entry']").ShouldBeEmpty();

        var adding = page.InvokeAsync(() => page.Find("[data-testid='header-add-link']").ClickAsync(new()));
        _dialogs.WaitForElement("input[data-testid='nav-link-title']");
        await _dialogs.InvokeAsync(() => _dialogs.Find("input[data-testid='nav-link-title']").InputAsync(new() { Value = "Docs" }));
        await _dialogs.InvokeAsync(() => _dialogs.Find("input[data-testid='nav-link-href']").InputAsync(new() { Value = "/docs" }));
        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-testid='nav-link-apply']").ClickAsync(new()));
        await adding;

        page.WaitForAssertion(() => page.Find("[data-header-item='link:1']").GetAttribute("data-placement").ShouldBe("Bar"));
        await page.Find("[data-testid='header-save']").ClickAsync(new());
        await Api.Received(1).SetSettingsAsync(SettingScope.Global, Arg.Is<IReadOnlyDictionary<string, string?>>(v =>
            HeaderItems.Parse(v[HeaderSettings.Items]).Single(i => i.Id == "link:1").Link!.Href == "/docs"
            && HeaderItems.Parse(v[HeaderSettings.Items]).Single(i => i.Id == "link:1").Link!.Title == "Docs"), Arg.Any<CancellationToken>());
    }

    private async Task ChooseOpenModeAsync(NavOpenMode mode)
    {
        var select = _dialogs.FindComponent<MudSelect<NavOpenMode>>();
        await _dialogs.InvokeAsync(() => select.Instance.ValueChanged.InvokeAsync(mode));
    }

    private IReadOnlyList<HeaderItemSetting> Saved() => HeaderItems.Parse(
        ((IReadOnlyDictionary<string, string?>)Api.ReceivedCalls().Last(c => c.GetMethodInfo().Name == nameof(Api.SetSettingsAsync)).GetArguments()[1]!)[HeaderSettings.Items]);

    // the same choice as in the navigation: another site by default in a new tab; in the layout it shows in the frame page if it allows it
    [Fact]
    public async Task A_link_chooses_how_it_opens_with_the_hint_for_another_site_in_the_layout()
    {
        var page = Render<HeaderConfiguration>();
        page.WaitForAssertion(() => page.Find("[data-testid='header-add-link']"));

        var adding = page.InvokeAsync(() => page.Find("[data-testid='header-add-link']").ClickAsync(new()));
        _dialogs.WaitForElement("input[data-testid='nav-link-title']");
        _dialogs.FindAll("[data-testid='nav-link-new-tab']").ShouldBeEmpty();
        await _dialogs.InvokeAsync(() => _dialogs.Find("input[data-testid='nav-link-title']").InputAsync(new() { Value = "Status" }));
        await _dialogs.InvokeAsync(() => _dialogs.Find("input[data-testid='nav-link-href']").InputAsync(new() { Value = "https://status.example.com" }));
        _dialogs.WaitForAssertion(() => _dialogs.FindComponent<MudSelect<NavOpenMode>>().Instance.ToStringFunc!(NavOpenMode.Default).ShouldBe("Default (in a new tab)"));
        _dialogs.FindAll("[data-testid='nav-link-frame-hint']").ShouldBeEmpty();
        await ChooseOpenModeAsync(NavOpenMode.InLayout);
        _dialogs.WaitForElement("[data-testid='nav-link-frame-hint']");
        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-testid='nav-link-apply']").ClickAsync(new()));
        await adding;
        page.WaitForAssertion(() => page.Find("[data-header-item='link:1']"));
        page.FindAll("[data-header-item='link:1'] [data-testid='header-new-tab']").ShouldBeEmpty();

        // edited back to the default: another site opens in a new tab, and the row says so
        await Menu(page, "link:1").ClickAsync(new());
        _popovers.WaitForElement("[data-testid='header-edit']");
        var editing = _popovers.InvokeAsync(() => _popovers.Find("[data-testid='header-edit']").ClickAsync(new()));
        _dialogs.WaitForElement("input[data-testid='nav-link-title']");
        _dialogs.FindComponent<MudSelect<NavOpenMode>>().Instance.Value.ShouldBe(NavOpenMode.InLayout);
        await _dialogs.InvokeAsync(() => _dialogs.Find("input[data-testid='nav-link-title']").InputAsync(new() { Value = "Status page" }));
        await ChooseOpenModeAsync(NavOpenMode.Default);
        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-testid='nav-link-apply']").ClickAsync(new()));
        await editing;
        page.WaitForAssertion(() => page.Find("[data-header-item='link:1'] [data-testid='header-new-tab']"));
        page.Find("[data-header-item='link:1']").TextContent.ShouldContain("Status page");

        await page.Find("[data-testid='header-save']").ClickAsync(new());
        Saved().Single(i => i.Id == "link:1").Link.ShouldBe(new HeaderLink("Status page", Icons.Material.Outlined.Link, "https://status.example.com"));
    }

    // a target follows its provider; the choice is saved with the item
    [Fact]
    public async Task An_entry_of_a_module_opens_as_its_provider_says_unless_chosen()
    {
        _provider.PickableAsync(Arg.Any<CancellationToken>()).Returns((IReadOnlyList<NavigationTarget>)[new NavigationTarget("7", "Sales", null)]);
        _provider.OpenMode("7").Returns(NavOpenMode.Standalone);
        Api.GetSettingsAsync(SettingScope.Global, default).ReturnsForAnyArgs(
        [
            new SettingValueDto(HeaderSettings.Items, """[{"id":"report:7","placement":"Bar","link":{"title":"Sales","icon":"x","target":"report:7"}}]""", true),
        ]);
        var page = Render<HeaderConfiguration>();
        page.WaitForAssertion(() => page.Find("[data-header-item='report:7'] [data-testid='header-new-tab']"));

        await Menu(page, "report:7").ClickAsync(new());
        _popovers.WaitForElement("[data-testid='header-edit']");
        var editing = _popovers.InvokeAsync(() => _popovers.Find("[data-testid='header-edit']").ClickAsync(new()));
        _dialogs.WaitForElement("input[data-testid='nav-link-title']");
        _dialogs.FindAll("input[data-testid='nav-link-href']").ShouldBeEmpty();
        _dialogs.FindComponent<MudSelect<NavOpenMode>>().Instance.ToStringFunc!(NavOpenMode.Default).ShouldBe("Default (in a new tab)");
        await ChooseOpenModeAsync(NavOpenMode.InLayout);
        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-testid='nav-link-apply']").ClickAsync(new()));
        await editing;
        page.WaitForAssertion(() => page.FindAll("[data-header-item='report:7'] [data-testid='header-new-tab']").ShouldBeEmpty());

        await page.Find("[data-testid='header-save']").ClickAsync(new());
        Saved().Single(i => i.Id == "report:7").Link.ShouldSatisfyAllConditions(
            l => l!.Target.ShouldBe("report:7"), l => l!.Href.ShouldBeNull(), l => l!.OpenMode.ShouldBe(NavOpenMode.InLayout));
    }

    [Fact]
    public async Task Saving_a_link_without_a_title_keeps_the_dialog_open_and_adds_nothing()
    {
        var page = Render<HeaderConfiguration>();
        page.WaitForAssertion(() => page.Find("[data-testid='header-add-link']"));
        var adding = page.InvokeAsync(() => page.Find("[data-testid='header-add-link']").ClickAsync(new()));
        _dialogs.WaitForElement("input[data-testid='nav-link-href']");
        await _dialogs.InvokeAsync(() => _dialogs.Find("input[data-testid='nav-link-href']").InputAsync(new() { Value = "javascript:x" }));

        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-testid='nav-link-apply']").ClickAsync(new()));

        _dialogs.Find("[data-testid='nav-link-dialog']");
        page.FindAll("[data-header-item^='link:']").ShouldBeEmpty();
        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-testid='nav-link-cancel']").ClickAsync(new()));
        await adding;
        page.FindAll("[data-header-item^='link:']").ShouldBeEmpty();
    }

    [Fact]
    public async Task Add_entry_lists_the_targets_of_the_providers_with_their_access_and_adds_the_picked_one()
    {
        _provider.PickableAsync(Arg.Any<CancellationToken>()).Returns((IReadOnlyList<NavigationTarget>)[new NavigationTarget("7", "Sales", "Group X")]);
        var page = Render<HeaderConfiguration>();
        page.WaitForAssertion(() => page.Find("[data-testid='header-add-entry'] button"));

        // the menu offers every kind of target (reports, pages, ...), so its label names none of them
        page.Find("[data-testid='header-add-entry'] button").TextContent.ShouldContain("Add entry");
        page.Find("[data-testid='header-add-entry'] button").TextContent.ShouldNotContain("report", Case.Insensitive);

        await page.Find("[data-testid='header-add-entry'] button").ClickAsync(new());
        _popovers.WaitForElement("[data-testid='header-pick-report:7']");
        _popovers.Find("[data-testid='header-pick-report:7']").TextContent.ShouldContain("Sales");
        _popovers.Find("[data-testid='header-pick-report:7-access']").TextContent.ShouldBe("Group X");
        await _popovers.InvokeAsync(() => _popovers.Find("[data-testid='header-pick-report:7']").ClickAsync(new()));

        page.WaitForAssertion(() => page.Find("[data-header-item='report:7']").GetAttribute("data-placement").ShouldBe("Bar"));
        await page.Find("[data-testid='header-save']").ClickAsync(new());
        await Api.Received(1).SetSettingsAsync(SettingScope.Global, Arg.Is<IReadOnlyDictionary<string, string?>>(v =>
            HeaderItems.Parse(v[HeaderSettings.Items]).Single(i => i.Id == "report:7").Link!.Target == "report:7"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Built_in_items_and_the_areas_are_not_deleted_and_the_areas_stay_in_place()
    {
        var page = Render<HeaderConfiguration>();
        page.WaitForAssertion(() => page.Find($"[data-header-item='{HeaderItems.Search}']"));

        await Menu(page, HeaderItems.Search).ClickAsync(new());
        _popovers.WaitForElement(".mud-menu-item");
        // no Delete for a built-in item (HideDisallowedActions); Indent, Outdent and Rename do not exist in the flat list of an area (Actions)
        var entries = _popovers.FindAll(".mud-menu-item").Select(i => i.TextContent.Split(" Ctrl")[0].Trim()).ToArray();
        entries.ShouldNotContain("Delete");
        entries.ShouldNotContain("Indent");
        entries.ShouldNotContain("Outdent");
        entries.ShouldNotContain("Rename");
        entries.ShouldContain("Move up");
        await Menu(page, HeaderItems.Search).ClickAsync(new());
        await Row(page, HeaderItems.Search).KeyDownAsync(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Delete" });
        page.Find($"[data-header-item='{HeaderItems.Search}']");

        (await page.InvokeAsync(() => Tree(page).RemoveAsync(NodeOf(page, nameof(HeaderPlacement.Bar))))).ShouldBeFalse();
        (await page.InvokeAsync(() => Tree(page).MoveDownAsync(NodeOf(page, nameof(HeaderPlacement.Bar))))).ShouldBeFalse();
        page.FindAll("[data-header-zone]").Select(z => z.GetAttribute("data-header-zone")).ShouldBe(["Bar", "Overflow", "Hidden"]);
    }

    [Fact]
    public async Task Another_administrators_save_shows_unless_the_page_holds_changes()
    {
        var realtime = Services.GetRequiredService<FakeRealtimeConnection>();
        var page = Render<HeaderConfiguration>();
        page.WaitForAssertion(() => realtime.Invocations.ShouldContain((Coworkee.Contracts.Realtime.RealtimeHubMethods.Subscribe, SettingTopics.Global)));
        page.WaitForAssertion(() => page.FindAll("[data-header-item]")[0].GetAttribute("data-header-item").ShouldBe(HeaderItems.About));

        Api.GetSettingsAsync(SettingScope.Global, default).ReturnsForAnyArgs(
        [
            new SettingValueDto(HeaderSettings.Items, """[{"id":"search","placement":"Bar"},{"id":"about","placement":"Overflow"}]""", true),
            new SettingValueDto(AiSettingNames.Display, null, false),
        ]);
        realtime.Push(SettingTopics.Global);
        page.WaitForAssertion(() => page.Find($"[data-header-item='{HeaderItems.About}']").GetAttribute("data-placement").ShouldBe(nameof(HeaderPlacement.Overflow)));

        // with a change of its own the page keeps it
        await page.Find("[data-testid='header-add-spacer']").ClickAsync(new());
        Api.ClearReceivedCalls();
        realtime.Push(SettingTopics.Global);

        _ = Api.DidNotReceiveWithAnyArgs().GetSettingsAsync(default, default);
        page.Find("[data-header-item='spacer']");
    }

    // a reload would replace the item the sheet edits: it waits until the sheet is closed
    [Fact]
    public async Task Another_administrators_save_waits_while_a_dialog_is_open()
    {
        var realtime = Services.GetRequiredService<FakeRealtimeConnection>();
        var page = Render<HeaderConfiguration>();
        page.WaitForAssertion(() => realtime.Invocations.ShouldContain((Coworkee.Contracts.Realtime.RealtimeHubMethods.Subscribe, SettingTopics.Global)));
        page.WaitForAssertion(() => page.Find($"[data-header-item='{HeaderItems.About}']"));
        await ActAsync(page, HeaderItems.About, "header-access");
        _dialogs.WaitForElement("[data-testid='visible-for-dialog']");

        Api.GetSettingsAsync(SettingScope.Global, default).ReturnsForAnyArgs(
        [
            new SettingValueDto(HeaderSettings.Items, """[{"id":"search","placement":"Bar"},{"id":"about","placement":"Overflow"}]""", true),
            new SettingValueDto(AiSettingNames.Display, null, false),
        ]);
        Api.ClearReceivedCalls();
        realtime.Push(SettingTopics.Global);
        _ = Api.DidNotReceiveWithAnyArgs().GetSettingsAsync(default, default);

        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-testid='visible-for-cancel']").ClickAsync(new()));

        page.WaitForAssertion(() => page.Find($"[data-header-item='{HeaderItems.About}']").GetAttribute("data-placement").ShouldBe(nameof(HeaderPlacement.Overflow)));
    }

    // what the save wrote is the page's state: a change made while it runs keeps the page dirty, another save elsewhere does not replace it
    [Fact]
    public async Task A_change_made_while_saving_stays_unsaved()
    {
        var realtime = Services.GetRequiredService<FakeRealtimeConnection>();
        var page = Render<HeaderConfiguration>();
        page.WaitForAssertion(() => realtime.Invocations.ShouldContain((Coworkee.Contracts.Realtime.RealtimeHubMethods.Subscribe, SettingTopics.Global)));
        page.WaitForAssertion(() => page.Find($"[data-header-item='{HeaderItems.About}']"));
        var gate = new TaskCompletionSource();
        Api.SetSettingsAsync(default, default!, default).ReturnsForAnyArgs(gate.Task);

        var saving = page.InvokeAsync(() => page.Find("[data-testid='header-save']").ClickAsync(new()));
        await page.InvokeAsync(() => page.Find("[data-testid='header-add-spacer']").ClickAsync(new()));
        gate.SetResult();
        await saving;

        Api.ClearReceivedCalls();
        realtime.Push(SettingTopics.Global);
        _ = Api.DidNotReceiveWithAnyArgs().GetSettingsAsync(default, default);
        page.Find("[data-header-item='spacer']");
    }

    // a deleted own item takes its Visible for along: a new item under the same id starts without one
    [Fact]
    public async Task A_deleted_item_takes_its_visible_for_along()
    {
        Api.GetSettingsAsync(SettingScope.Global, default).ReturnsForAnyArgs(
        [
            new SettingValueDto(HeaderSettings.Items, """[{"id":"link:1","placement":"Bar","permissions":["Mail.A"],"link":{"title":"Old","icon":"x","href":"/old"}}]""", true),
            new SettingValueDto(AiSettingNames.Display, null, false),
        ]);
        var page = Render<HeaderConfiguration>();
        page.WaitForAssertion(() => page.Find("[data-header-item='link:1'] [data-testid='header-access-badge']"));

        await Menu(page, "link:1").ClickAsync(new());
        _popovers.WaitForElement(".mud-menu-item");
        await _popovers.InvokeAsync(() => MenuItem("Delete").ClickAsync(new()));
        page.WaitForAssertion(() => page.FindAll("[data-header-item='link:1']").ShouldBeEmpty());
        var adding = page.InvokeAsync(() => page.Find("[data-testid='header-add-link']").ClickAsync(new()));
        _dialogs.WaitForElement("input[data-testid='nav-link-title']");
        await _dialogs.InvokeAsync(() => _dialogs.Find("input[data-testid='nav-link-title']").InputAsync(new() { Value = "Docs" }));
        await _dialogs.InvokeAsync(() => _dialogs.Find("input[data-testid='nav-link-href']").InputAsync(new() { Value = "/docs" }));
        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-testid='nav-link-apply']").ClickAsync(new()));
        await adding;
        page.WaitForAssertion(() => page.Find("[data-header-item='link:1']"));
        page.FindAll("[data-header-item='link:1'] [data-testid='header-access-badge']").ShouldBeEmpty();

        await page.Find("[data-testid='header-save']").ClickAsync(new());

        Saved().Single(i => i.Id == "link:1").Permissions.ShouldBeNull();
    }

    // what a newer version stored with an item stays with it through a save
    [Fact]
    public async Task A_save_keeps_properties_of_an_item_this_version_does_not_know()
    {
        Api.GetSettingsAsync(SettingScope.Global, default).ReturnsForAnyArgs(
        [
            new SettingValueDto(HeaderSettings.Items, """[{"id":"about","placement":"Bar","pinned":true},{"id":"search","placement":"Bar","later":{"x":1}}]""", true),
            new SettingValueDto(AiSettingNames.Display, null, false),
        ]);
        var page = Render<HeaderConfiguration>();
        page.WaitForAssertion(() => page.FindAll("[data-header-item]")[0].GetAttribute("data-header-item").ShouldBe(HeaderItems.About));

        await ActAsync(page, HeaderItems.Theme, "header-place-Overflow");
        await page.Find("[data-testid='header-save']").ClickAsync(new());

        Saved().Single(i => i.Id == HeaderItems.About).Extra!["pinned"].GetBoolean().ShouldBeTrue();
        Saved().Single(i => i.Id == HeaderItems.Search).Extra!["later"].GetProperty("x").GetInt32().ShouldBe(1);
        Saved().Single(i => i.Id == HeaderItems.Theme).Extra.ShouldBeNull();
    }

    private sealed class Bar : IAppBarContributor
    {
        public IEnumerable<AppBarItem> Items => [new(typeof(LayoutCustomizationTests.LanguageSwitch), Id: "groups", Title: "Groups")];
    }

    private async Task ConfirmAsync(string button)
    {
        _dialogs.WaitForAssertion(() => _dialogs.FindAll("button").ShouldContain(b => b.TextContent.Trim() == button));
        await _dialogs.InvokeAsync(() => _dialogs.FindAll("button").First(b => b.TextContent.Trim() == button).ClickAsync(new()));
    }
}
