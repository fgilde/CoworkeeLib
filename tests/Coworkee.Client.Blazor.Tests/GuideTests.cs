using System.Security.Claims;
using System.Text.Json;
using Bunit;
using Coworkee.Client.Blazor.Ai;
using Coworkee.Client.Blazor.Components;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Client.Blazor.Pages;
using Coworkee.Client.Blazor.Pages.Admin;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Settings;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using MudBlazor.Services;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

// highlight, find_anchor and open_tab: the assistant shows where things are
public sealed class GuideTests : ClientTestBase
{
    private readonly BunitJSModuleInterop _guide;

    public GuideTests()
    {
        Api.GetSetupStatusAsync(Arg.Any<CancellationToken>()).Returns(new SetupStatusDto(true));
        Services.AddSingleton<INavigationContributor>(new LayoutCustomizationTests.StaticNavigation(
            new CoworkeeNavItem("Users", "/admin/users", Icons.Material.Outlined.Person, "Identity.Users.View", Group: "Administration"),
            new CoworkeeNavItem("Themes", "/admin/themes", Icons.Material.Outlined.Palette, Group: "Administration/System")));
        Services.AddOptions<NavigationMenuOptions>();
        Api.GetSettingDefinitionsAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns([]);
        Api.GetSettingsAsync(Arg.Any<SettingScope>(), Arg.Any<CancellationToken>()).Returns([]);
        Api.GetMyProfileAsync(Arg.Any<CancellationToken>()).Returns(new ProfileDto("ada@acme.test", "Ada", null, null));
        AddAuthorization().SetAuthorized("Ada").SetClaims(new Claim("sub", Guid.NewGuid().ToString())).SetPolicies("perm:" + SettingsPermissions.Manage);
        _guide = JSInterop.SetupModule(GuideSpotlight.Module);
    }

    private Task<AssistantActionResult> RunAsync(string name, string arguments) =>
        Services.GetServices<IAssistantClientAction>().Single(a => a.Name == name).RunAsync(JsonDocument.Parse(arguments).RootElement, Xunit.TestContext.Current.CancellationToken);

    private static string Answer(AssistantActionResult result) => JsonSerializer.Serialize(result.Answer, Contracts.CoworkeeJson.Web);

    private void Phone()
    {
        var viewport = Substitute.For<IBrowserViewportService>();
        viewport.SubscribeAsync(Arg.Any<Guid>(), Arg.Any<Action<BrowserViewportEventArgs>>(), Arg.Any<ResizeOptions?>(), Arg.Any<bool>()).Returns(call =>
        {
            call.Arg<Action<BrowserViewportEventArgs>>()(new BrowserViewportEventArgs(Guid.Empty, new BrowserWindowSize { Width = 390, Height = 844 }, Breakpoint.Xs, true));
            return Task.CompletedTask;
        });
        Services.AddSingleton(viewport);
    }

    [Fact]
    public async Task Highlight_opens_the_drawer_and_the_group_before_the_spotlight()
    {
        Phone();
        var layout = Render<CoworkeeLayout>(p => p.Add(l => l.Body, (RenderFragment)(b => b.AddContent(0, "body"))));
        layout.WaitForAssertion(() => layout.Find("[data-testid='nav-drawer']").ClassList.ShouldContain("mud-drawer--closed"));
        var shown = false;
        _guide.Setup<bool>("show", _ =>
        {
            // the drawer and the groups above the entry are open when the spotlight looks for it
            shown = !layout.Find("[data-testid='nav-drawer']").ClassList.Contains("mud-drawer--closed") && layout.FindAll("[data-nav='/admin/themes']").Count == 1;
            return true;
        }).SetResult(true);

        var result = await layout.InvokeAsync(() => RunAsync("highlight", """{"target":"nav:/admin/themes","text":"Your themes live here."}"""));

        Answer(result).ShouldBe("""{"status":"shown"}""");
        shown.ShouldBeTrue();
        _guide.Invocations["show"].Single().Arguments.ShouldBe(["nav:/admin/themes", "Your themes live here.", "Got it"]);
    }

    // the anchors must not come between the sticky tabs and their MudTabs: their styles and script select it as a direct child
    [Fact]
    public void The_tab_anchor_keeps_the_sticky_tabs_structure()
    {
        var page = Render<Settings>();

        page.WaitForAssertion(() => page.Find("[data-guide-tabs='settings'] .cw-tabs-stick-merge > .mud-tabs .cw-guide-tab-tenant"));
    }

    [Fact]
    public async Task Highlight_switches_to_the_tab_of_a_setting()
    {
        _guide.Setup<bool>("show", _ => true).SetResult(true);
        var page = Render<Settings>();
        var tabs = Services.GetRequiredService<AssistantSurface>().Tabs.Single();
        tabs.Tabs.Select(t => t.Key).ShouldBe(["system", "tenant"]);
        page.WaitForAssertion(() => tabs.Active().ShouldBe("system"));

        var result = await page.InvokeAsync(() => RunAsync("highlight", """{"target":"setting:tenant:Ui.Title","text":"The title of the app."}"""));

        Answer(result).ShouldBe("""{"status":"shown"}""");
        page.WaitForAssertion(() => tabs.Active().ShouldBe("tenant"));
    }

    [Fact]
    public async Task Highlight_answers_not_found_for_a_target_that_stays_hidden()
    {
        _guide.Setup<bool>("show", _ => true).SetResult(false);

        var result = await RunAsync("highlight", """{"target":"table:orders:export","text":"Export"}""");

        result.Succeeded.ShouldBeFalse();
        Answer(result).ShouldBe("""{"status":"not_found"}""");
    }

    [Fact]
    public async Task Highlight_clips_the_text_and_refuses_unknown_kinds()
    {
        _guide.Setup<bool>("show", _ => true).SetResult(true);

        await RunAsync("highlight", JsonSerializer.Serialize(new { target = "appbar:search", text = new string('x', 300) }));
        var refused = await RunAsync("highlight", """{"target":"javascript:alert(1)","text":"x"}""");

        var text = (string)_guide.Invocations["show"].Single().Arguments[1]!;
        text.Length.ShouldBe(AssistantHighlightAction.MaxText);
        text.ShouldEndWith("…");
        Answer(refused).ShouldBe("""{"status":"not_found"}""");
    }

    [Fact]
    public async Task Open_tab_switches_a_registered_tab_and_answers_not_found_otherwise()
    {
        var page = Render<Profile>();
        page.WaitForElement("[data-guide-tabs='profile']");
        var tabs = Services.GetRequiredService<AssistantSurface>().Tabs.Single();

        var opened = await page.InvokeAsync(() => RunAsync("open_tab", """{"tab":"Security"}"""));
        var missing = await page.InvokeAsync(() => RunAsync("open_tab", """{"tab":"nope"}"""));

        Answer(opened).ShouldBe("""{"status":"opened","tab":"tab:profile:security"}""");
        page.WaitForAssertion(() => tabs.Active().ShouldBe("security"));
        Answer(missing).ShouldBe("""{"status":"not_found","tab":"nope"}""");
        missing.Succeeded.ShouldBeFalse();
    }

    [Fact]
    public async Task Find_anchor_lists_nav_and_page_anchors_the_user_sees()
    {
        _guide.Setup<GuideAnchorInfo[]>("anchors", _ => true).SetResult([new("table:orders:export", "Export"), new("appbar:search", "Search")]);

        var themes = await RunAsync("find_anchor", """{"text":"themes"}""");
        var export = await RunAsync("find_anchor", """{"text":"export"}""");
        var all = await RunAsync("find_anchor", "{}");

        ((IEnumerable<GuideAnchorInfo>)themes.Answer!.GetType().GetProperty("anchors")!.GetValue(themes.Answer)!).ShouldBe([new("nav:/admin/themes", "Administration > System > Themes")]);
        Answer(export).ShouldBe("""{"anchors":[{"key":"table:orders:export","label":"Export"}]}""");
        // users needs a permission the user lacks
        Answer(all).ShouldNotContain("/admin/users");
    }

    [Fact]
    public void Tab_anchors_reveal_the_setting_tab_of_the_user_on_the_profile()
    {
        var surface = Services.GetRequiredService<AssistantSurface>();
        var opened = new List<string>();
        using var profile = surface.Register(new AssistantTabs("profile", [new("profile", "Profile"), new("settings", "Settings")], () => "profile", key =>
        {
            opened.Add(key);
            return Task.CompletedTask;
        }));

        surface.RevealAsync("setting:user:Ui.Language").Wait(Xunit.TestContext.Current.CancellationToken);
        surface.RevealAsync("tab:profile:profile").Wait(Xunit.TestContext.Current.CancellationToken);

        opened.ShouldBe(["settings"]);
    }

    private void LibraryPages()
    {
        foreach (var page in Navigation.LibraryPages.All)
        {
            Services.AddSingleton(page);
        }

        Services.AddCoworkeeSettings<AppConfigurationEditorTests.SampleConfig>(section: "Sample", title: "Sample");
        Api.GetSettingDefinitionsAsync(false, Arg.Any<CancellationToken>()).Returns(
        [
            new SettingGroupDto("Ai", "Assistant",
            [
                new SettingDefinitionDto("Ai.MaxToolRounds", "Max tool rounds", "How often the assistant may call tools for one answer.", SettingType.Int, "8", [SettingScope.Global], null),
                new SettingDefinitionDto("Ai.Greeting", "Greeting", null, SettingType.String, null, [SettingScope.Tenant], null),
            ]),
        ]);
    }

    [Fact]
    public async Task Find_setting_finds_app_sections_and_setting_definitions_with_their_anchor()
    {
        LibraryPages();

        var rounds = await RunAsync("find_setting", """{"text":"max tool rounds"}""");
        var sample = await RunAsync("find_setting", """{"text":"limit"}""");

        Answer(rounds).ShouldStartWith("""{"settings":[{"label":"Max tool rounds","group":"Assistant","scope":"system","page":"/cw/admin/settings","anchor":"setting:system:Ai.MaxToolRounds"}""");
        Answer(sample).ShouldContain("setting:Sample:Limit");
    }

    [Fact]
    public async Task Find_setting_finds_the_users_own_settings_on_the_profile()
    {
        LibraryPages();
        // every signed-in user has his own settings, also without the permission for the settings page
        AddAuthorization().SetAuthorized("Bob");
        Api.GetSettingDefinitionsAsync(true, Arg.Any<CancellationToken>()).Returns(
        [
            new SettingGroupDto("Localization", "Localization",
            [
                new SettingDefinitionDto("Localization.Culture", "Default language", null, SettingType.Language, "en", [SettingScope.Tenant, SettingScope.User], null),
                new SettingDefinitionDto(Contracts.Theming.ThemeSettings.Mode, "Color mode language", null, SettingType.String, null, [SettingScope.User], null),
            ]),
        ]);

        var result = await RunAsync("find_setting", """{"text":"where do I change my language"}""");

        Answer(result).ShouldBe("""{"settings":[{"label":"Language","group":"Localization","scope":"user","page":"/profile/settings","anchor":"setting:user:Localization.Culture"}]}""");
    }

    [Fact]
    public async Task Find_setting_answers_nothing_without_the_settings_permission()
    {
        LibraryPages();
        AddAuthorization().SetAuthorized("Bob");

        var result = await RunAsync("find_setting", """{"text":"max tool rounds"}""");

        Answer(result).ShouldBe("""{"settings":[]}""");
    }

    [Fact]
    public async Task Find_setting_leaves_system_settings_to_the_system_organisation()
    {
        LibraryPages();
        AddAuthorization().SetAuthorized("Eve").SetClaims(new Claim(Security.SystemTenant.ClaimType, "false")).SetPolicies("perm:" + SettingsPermissions.Manage);

        var tenant = await RunAsync("find_setting", """{"text":"greeting rounds limit"}""");

        Answer(tenant).ShouldBe("""{"settings":[{"label":"Greeting","group":"Assistant","scope":"tenant","page":"/cw/admin/settings","anchor":"setting:tenant:Ai.Greeting"}]}""");
    }
}
