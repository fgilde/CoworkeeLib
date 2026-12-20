using System.Text.Json;
using Bunit;
using Coworkee.Client.Blazor.Pages.Admin;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Realtime;
using Coworkee.Contracts.Settings;
using Coworkee.Contracts.Theming;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using static Coworkee.Client.Blazor.Tests.SettingsFormTests;

namespace Coworkee.Client.Blazor.Tests;

public sealed partial class SignInConfigurationTests
{
    private static readonly SignInProviderDto Keycloak = Provider("keycloak", ExternalProviderType.Keycloak, SignInProviderSource.Code, "Keycloak", 0, defaultLabel: "Company login");
    private static readonly SignInProviderDto GitHub = Provider("github", ExternalProviderType.GitHub, SignInProviderSource.Ui, "GitHub", 1);

    [Fact]
    public void Lists_password_and_providers_with_icon_source_and_switch()
    {
        Providers();
        var page = RenderPage();

        page.WaitForAssertion(() => Methods(page).ShouldBe(["password", "keycloak", "github"]));
        page.Find("[data-method='password']").TextContent.ShouldContain("Password");
        var keycloak = page.Find("[data-method='keycloak']");
        keycloak.QuerySelector("[data-testid='sign-in-method-icon']").ShouldNotBeNull();
        keycloak.QuerySelector("[data-source='Code']")!.TextContent.ShouldContain("From code");
        keycloak.QuerySelector("[data-source='Code'] svg").ShouldNotBeNull();
        keycloak.TextContent.ShouldContain("Company login");
        var github = page.Find("[data-method='github']");
        github.QuerySelector("[data-source='Ui']")!.TextContent.ShouldContain("Added here");
        github.QuerySelector("[data-source='Ui'] svg").ShouldBeNull();
        github.TextContent.ShouldContain("Sign in with GitHub");
        Methods(page).ShouldAllBe(m => MethodSwitch(page, m).HasAttribute("checked"));
        page.FindAll("[data-testid='sign-in-methods-forced']").ShouldBeEmpty();
    }

    [Fact]
    public async Task Switching_a_provider_off_saves_the_remaining_methods()
    {
        Providers();
        var page = RenderPage();
        page.WaitForAssertion(() => MethodSwitch(page, "keycloak"));

        MethodSwitch(page, "keycloak").Change(false);
        page.Find("[data-testid='sign-in-dirty']");
        await page.Find("[data-testid='sign-in-save']").ClickAsync(new());

        await Api.Received(1).SetSettingsAsync(SettingScope.Global, Arg.Is<IReadOnlyDictionary<string, string?>>(c =>
            c.Count == 1 && c[AuthSettings.SignInMethods] == "password,github"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Switching_everything_on_saves_all()
    {
        Stored(AuthSettings.SignInMethods, "password,keycloak");
        Providers(new SignInMethodsDto(true, ["keycloak"], false, null));
        var page = RenderPage();
        page.WaitForAssertion(() => MethodSwitch(page, "github").HasAttribute("checked").ShouldBeFalse());

        MethodSwitch(page, "github").Change(true);
        await page.Find("[data-testid='sign-in-save']").ClickAsync(new());

        // empty, not unset: every method, also providers added later (unset would fall back to the login mode)
        await Api.Received(1).SetSettingsAsync(SettingScope.Global, Arg.Is<IReadOnlyDictionary<string, string?>>(c =>
            c.Count == 1 && c[AuthSettings.SignInMethods] == string.Empty), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Without_a_stored_selection_the_stored_login_mode_shows_and_a_switch_starts_a_selection()
    {
        Stored(AuthSettings.LoginMode, nameof(LoginMode.Internal));
        Providers(new SignInMethodsDto(true, [], false, null));
        var page = RenderPage();
        page.WaitForAssertion(() => MethodSwitch(page, "keycloak"));

        Methods(page).Where(m => MethodSwitch(page, m).HasAttribute("checked")).ShouldBe(["password"]);
        MethodSwitch(page, "keycloak").Change(true);
        await page.Find("[data-testid='sign-in-save']").ClickAsync(new());

        await Api.Received(1).SetSettingsAsync(SettingScope.Global, Arg.Is<IReadOnlyDictionary<string, string?>>(c =>
            c.Count == 1 && c[AuthSettings.SignInMethods] == "password,keycloak"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void A_selection_the_host_fixes_shows_read_only_with_a_hint()
    {
        Definitions(fixedMethods: "password");
        Providers(new SignInMethodsDto(true, [], false, null));
        var page = RenderPage();

        page.WaitForAssertion(() => page.Find("[data-testid='sign-in-methods-fixed']").TextContent
            .ShouldContain("The host fixes password in its configuration; the stored value applies once it no longer does."));
        page.FindAll("[data-testid='sign-in-methods-list'] [data-method] input[type='checkbox']").ShouldAllBe(s => s.HasAttribute("disabled"));
    }

    [Fact]
    public void A_list_that_cannot_be_loaded_says_why_instead_of_failing()
    {
        SignInProviders.GetAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("The network is down."));
        var page = RenderPage();

        page.WaitForAssertion(() => page.Find("[data-testid='sign-in-providers-error']").TextContent.ShouldContain("The network is down."));
        Labels(page).ShouldContain("Passkeys");
    }

    [Fact]
    public async Task The_menu_moves_a_provider_up_and_down_without_dragging()
    {
        Providers();
        var page = RenderPage();
        page.WaitForAssertion(() => page.Find("[data-method='keycloak'] [data-testid='sign-in-provider-menu'] button"));

        await page.Find("[data-method='keycloak'] [data-testid='sign-in-provider-menu'] button").ClickAsync(new());
        _popovers.WaitForAssertion(() => _popovers.Find("[data-testid='sign-in-provider-up']").ClassList.ShouldContain("mud-disabled"));
        _popovers.Find("[data-testid='sign-in-provider-down']").ClassList.ShouldNotContain("mud-disabled");
        await _popovers.InvokeAsync(() => _popovers.Find("[data-testid='sign-in-provider-down']").ClickAsync(new()));

        await SignInProviders.Received(1).ReorderAsync(Arg.Is<IReadOnlyList<Guid>>(ids => ids.SequenceEqual(new[] { GitHub.Id, Keycloak.Id })), Arg.Any<CancellationToken>());
        page.WaitForAssertion(() => Methods(page).ShouldBe(["password", "github", "keycloak"]));
    }

    [Fact]
    public void The_last_method_that_is_on_cannot_be_switched_off()
    {
        Stored(AuthSettings.SignInMethods, "github");
        Providers(new SignInMethodsDto(false, ["github"], false, null));
        var page = RenderPage();

        page.WaitForAssertion(() => MethodSwitch(page, "github").HasAttribute("disabled").ShouldBeTrue());
        MethodSwitch(page, "github").HasAttribute("checked").ShouldBeTrue();
        MethodSwitch(page, "password").HasAttribute("disabled").ShouldBeFalse();
    }

    [Fact]
    public void A_forced_password_shows_the_warning()
    {
        Stored(AuthSettings.SignInMethods, "gone");
        Providers(new SignInMethodsDto(true, [], true, null));
        var page = RenderPage();

        page.WaitForAssertion(() => page.Find("[data-testid='sign-in-methods-forced']").TextContent.ShouldContain("None of the chosen methods works, so the password stays on."));
    }

    [Fact]
    public async Task Dragging_a_row_reorders_the_providers()
    {
        Providers();
        var page = RenderPage();
        page.WaitForAssertion(() => Methods(page).ShouldBe(["password", "keycloak", "github"]));

        await page.InvokeAsync(() => page.FindComponent<MudDropContainer<SignInProviderDto>>().Instance.ItemDropped
            .InvokeAsync(new MudItemDropInfo<SignInProviderDto>(GitHub, "providers", 0)));

        await SignInProviders.Received(1).ReorderAsync(Arg.Is<IReadOnlyList<Guid>>(ids => ids.SequenceEqual(new[] { GitHub.Id, Keycloak.Id })), Arg.Any<CancellationToken>());
        page.WaitForAssertion(() => Methods(page).ShouldBe(["password", "github", "keycloak"]));
    }

    [Fact]
    public async Task A_provider_change_elsewhere_reloads_the_list()
    {
        Providers();
        var page = RenderPage();
        page.WaitForAssertion(() => Methods(page).Count.ShouldBe(3));
        SignInProviders.GetAsync(Arg.Any<CancellationToken>()).Returns(new SignInProvidersDto([GitHub], [ExternalProviderType.GitHub], "https://auth.test",
            new SignInMethodsDto(true, ["github"], false, null)));

        await page.InvokeAsync(() => Services.GetRequiredService<FakeRealtimeConnection>().Push(RealtimeTopics.Type("SignInProvider"), RealtimeEventTypes.EntityChanged,
            new EntityChangedPayload("SignInProvider", Keycloak.Id.ToString(), EntityChangedPayload.Deleted, [])));

        page.WaitForAssertion(() => Methods(page).ShouldBe(["password", "github"]));
        await SignInProviders.Received(2).GetAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Skip_shows_only_for_one_external_method()
    {
        Providers();
        var page = RenderPage();
        page.WaitForAssertion(() => MethodSwitch(page, "password"));
        Labels(page).ShouldNotContain("Go straight to the only sign-in provider");

        MethodSwitch(page, "password").Change(false);
        Labels(page).ShouldNotContain("Go straight to the only sign-in provider");
        MethodSwitch(page, "github").Change(false);

        page.WaitForAssertion(() => Labels(page).ShouldContain("Go straight to the only sign-in provider"));
    }

    [Fact]
    public async Task Appearance_opens_as_usual_after_the_detour_from_methods()
    {
        Api.GetAppConfigurationAsync(SignInDesign.Section, Arg.Any<CancellationToken>()).Returns(Design(new SignInDesign
        {
            Layout = SignInLayouts.Card,
            Designs = [new NamedSignInDesign { Key = "night", Name = "Night", Layout = SignInLayouts.Split }],
            ActiveDesign = "night",
        }));
        Providers();
        var page = RenderPage();
        page.WaitForAssertion(() => page.Find("[data-testid='sign-in-methods-buttons-link']"));
        await page.InvokeAsync(() => page.Find("[data-testid='sign-in-methods-buttons-link']").ClickAsync(new()));
        page.WaitForAssertion(() => page.Find("[data-testid='sign-in-design'] h6").TextContent.ShouldBe("Night"));

        Open(page, "Texts");
        Open(page, "Appearance");

        page.WaitForAssertion(() => page.Find("[data-testid='sign-in-design'] h6").TextContent.ShouldBe("Default design"));
        page.Find("[data-testid='sign-in-section-buttons']").ClassList.ShouldNotContain("mud-panel-expanded");
    }

    [Fact]
    public async Task Button_style_lives_in_the_design_editor()
    {
        Api.GetAppConfigurationAsync(SignInDesign.Section, Arg.Any<CancellationToken>()).Returns(Design(new SignInDesign
        {
            Layout = SignInLayouts.Card,
            Designs = [new NamedSignInDesign { Key = "night", Name = "Night", Layout = SignInLayouts.Split }],
            ActiveDesign = "night",
        }));
        Providers();
        var page = RenderPage();
        page.WaitForAssertion(() => page.Find("[data-testid='sign-in-methods-buttons-link']"));
        page.FindAll("[data-testid='sign-in-provider-buttons-content']").ShouldBeEmpty();
        page.Find("[data-testid='sign-in-provider-buttons-hint']").TextContent.ShouldContain("The style of the provider buttons belongs to the design.");

        await page.InvokeAsync(() => page.Find("[data-testid='sign-in-methods-buttons-link']").ClickAsync(new()));

        // the tab Appearance with the active design and its section Buttons open
        page.WaitForAssertion(() => page.Find("[data-testid='sign-in-design'] h6").TextContent.ShouldBe("Night"));
        page.Find("[data-testid='sign-in-design-tile'][data-key='night']").GetAttribute("aria-selected").ShouldBe("true");
        page.Find("[data-testid='sign-in-section-buttons']").ClassList.ShouldContain("mud-panel-expanded");
        page.Find("[data-provider-buttons='IconAndText']").TextContent.ShouldContain("recommended");
        await page.Find("[data-provider-buttons='IconOnly']").ClickAsync(new());
        await page.Find("[data-provider-button-colors='Brand']").ClickAsync(new());
        await page.Find("[data-testid='sign-in-save']").ClickAsync(new());

        await Api.Received(1).SaveAppConfigurationAsync(SignInDesign.Section, Arg.Is<JsonElement>(v => v.GetProperty("providerButtons").ValueKind == JsonValueKind.Null),
            Arg.Any<CancellationToken>());
        await Api.Received(1).SaveAppConfigurationAsync(SignInDesign.Section, Arg.Is<JsonElement>(v =>
            v.GetProperty("designs")[0].GetProperty("providerButtons").GetString() == "IconOnly"
            && v.GetProperty("designs")[0].GetProperty("providerButtonColors").GetString() == "Brand"), Arg.Any<CancellationToken>());
        await Api.DidNotReceiveWithAnyArgs().SetSettingsAsync(default, default!, default);
    }

    [Fact]
    public async Task Test_opens_the_auth_servers_test_page()
    {
        Providers();
        var page = RenderPage();
        page.WaitForAssertion(() => page.Find("[data-method='github'] [data-testid='sign-in-provider-menu'] button"));

        await page.Find("[data-method='github'] [data-testid='sign-in-provider-menu'] button").ClickAsync(new());
        await _popovers.InvokeAsync(() => _popovers.Find("[data-testid='sign-in-provider-test']").ClickAsync(new()));

        JSInterop.VerifyInvoke("open").Arguments[0].ShouldBe("https://auth.test/Account/TestProvider?scheme=github");
    }

    [Fact]
    public async Task Adding_a_provider_offers_the_hosts_types_keeps_taken_schemes_and_reloads_after_saving()
    {
        var dialogs = Render<MudDialogProvider>();
        Providers();
        SignInProviders.CreateAsync(Arg.Any<SignInProviderRequest>(), Arg.Any<CancellationToken>()).Returns(GitHub);
        var page = RenderPage();
        page.WaitForAssertion(() => page.Find("[data-testid='sign-in-provider-add']"));

        var adding = page.InvokeAsync(() => page.Find("[data-testid='sign-in-provider-add']").ClickAsync(new()));
        dialogs.WaitForAssertion(() => dialogs.Find("[data-testid='sign-in-provider-gallery']"));
        dialogs.Find("[data-type='Google']").HasAttribute("disabled").ShouldBeTrue();
        dialogs.Find("[data-type='GitHub']").Click();
        // the form replaces the gallery after the click; on a busy machine it renders a moment later
        dialogs.WaitForAssertion(() => dialogs.Find("[data-testid='sign-in-provider-dialog']").TextContent.ShouldContain("Another sign-in method uses this scheme."));
        dialogs.Find("[data-field='scheme'] input").Input("github-work");
        dialogs.Find("[data-field='ClientId'] input").Input("client");
        dialogs.Find("[data-field='ClientSecret'] input").Input("secret");
        await dialogs.InvokeAsync(() => dialogs.Find("[data-testid='sign-in-provider-save']").ClickAsync(new()));
        await adding;

        await SignInProviders.Received(1).CreateAsync(Arg.Is<SignInProviderRequest>(r => r.Scheme == "github-work" && r.Type == ExternalProviderType.GitHub), Arg.Any<CancellationToken>());
        await SignInProviders.Received(2).GetAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Deleting_the_last_method_explains_why()
    {
        var dialogs = Render<MudDialogProvider>();
        Providers();
        SignInProviders.DeleteAsync(GitHub.Id, Arg.Any<CancellationToken>()).ThrowsAsync(new Blazor.Api.ApiException(409, "sign_in.last_method", null));
        var page = RenderPage();
        page.WaitForAssertion(() => page.Find("[data-method='github'] [data-testid='sign-in-provider-menu'] button"));
        page.FindAll("[data-method='keycloak'] [data-testid='sign-in-provider-menu'] button").Count.ShouldBe(1);

        await page.Find("[data-method='github'] [data-testid='sign-in-provider-menu'] button").ClickAsync(new());
        var deleting = _popovers.InvokeAsync(() => _popovers.Find("[data-testid='sign-in-provider-delete']").ClickAsync(new()));
        dialogs.WaitForAssertion(() => dialogs.FindAll("button").Any(b => b.TextContent.Trim() == "Delete").ShouldBeTrue());
        await dialogs.InvokeAsync(() => dialogs.FindAll("button").First(b => b.TextContent.Trim() == "Delete").ClickAsync(new()));
        await deleting;

        await SignInProviders.Received(1).DeleteAsync(GitHub.Id, Arg.Any<CancellationToken>());
        Services.GetRequiredService<ISnackbar>().ShownSnackbars.ShouldContain(s => s.Message.Contains("is the last way to sign in"));
    }

    [Fact]
    public void Providers_from_code_cannot_be_deleted()
    {
        Providers();
        var page = RenderPage();
        page.WaitForAssertion(() => page.Find("[data-method='keycloak'] [data-testid='sign-in-provider-menu'] button").Click());

        _popovers.WaitForAssertion(() => _popovers.Find("[data-testid='sign-in-provider-edit']"));
        _popovers.FindAll("[data-testid='sign-in-provider-delete']").ShouldBeEmpty();
    }

    [Fact]
    public void Other_tenants_see_no_provider_list()
    {
        Providers();
        var page = RenderPage(system: false);

        page.WaitForAssertion(() => Tabs(page).ShouldBe(["Security"]));
        page.FindAll("[data-testid='sign-in-methods-list']").ShouldBeEmpty();
        SignInProviders.DidNotReceiveWithAnyArgs().GetAsync(default);
    }

    private void Providers(SignInMethodsDto? methods = null) =>
        SignInProviders.GetAsync(Arg.Any<CancellationToken>()).Returns(new SignInProvidersDto([Keycloak, GitHub], [ExternalProviderType.Keycloak, ExternalProviderType.GitHub],
            "https://auth.test", methods ?? new SignInMethodsDto(true, ["keycloak", "github"], false, null)));

    private void Stored(string name, string value) =>
        Api.GetSettingsAsync(Arg.Any<SettingScope>(), Arg.Any<CancellationToken>()).Returns([new SettingValueDto(AuthSettings.MaxSessionsPerUser, "3", true), new SettingValueDto(name, value, true)]);

    private static List<string> Methods(IRenderedComponent<SignInConfiguration> page) =>
        [.. page.FindAll("[data-testid='sign-in-methods-list'] [data-method]").Select(r => r.GetAttribute("data-method")!)];

    private static AngleSharp.Dom.IElement MethodSwitch(IRenderedComponent<SignInConfiguration> page, string method) =>
        page.Find($"[data-testid='sign-in-methods-list'] [data-method='{method}'] input[type='checkbox']");

    private static SignInProviderDto Provider(string scheme, ExternalProviderType type, SignInProviderSource source, string name, int order, string? defaultLabel = null) =>
        new(Guid.CreateVersion7(), scheme, type, source, name, null, defaultLabel, order, null, null, "client", source == SignInProviderSource.Ui, null, null, null, null, [], false);
}
