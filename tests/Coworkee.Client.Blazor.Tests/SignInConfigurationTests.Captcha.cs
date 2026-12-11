using Bunit;
using Coworkee.Client.Blazor.Pages.Admin;
using Coworkee.Contracts.Captcha;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Settings;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using static Coworkee.Client.Blazor.Tests.SettingsFormTests;

namespace Coworkee.Client.Blazor.Tests;

public sealed partial class SignInConfigurationTests
{
    private static readonly CaptchaProviderDto Main = new(Guid.Parse("0193a000-0000-7000-8000-000000000001"), "Main", CaptchaProviderType.Turnstile, "1x00000000000000000000AA", true, null, true);
    private static readonly CaptchaProviderDto Spare = new(Guid.Parse("0193a000-0000-7000-8000-000000000002"), "Spare", CaptchaProviderType.HCaptcha, "10000000-ffff-ffff-ffff-000000000001", true, null, false);

    [Fact]
    public async Task The_captcha_tab_lists_the_providers_and_saves_the_choices_and_fail_open_with_the_save_bar()
    {
        CaptchaSetup();
        var page = RenderPage();
        page.WaitForAssertion(() => Tabs(page).ShouldContain("Captcha"));
        Open(page, "Captcha");

        var rows = page.FindAll("[data-testid='captcha-providers'] tbody tr");
        rows.Select(r => r.QuerySelector("[data-testid='captcha-provider-name']")!.TextContent).ShouldBe(["Main", "Spare"]);
        rows[0].TextContent.ShouldContain("Cloudflare Turnstile");
        rows[0].TextContent.ShouldContain("1x00000000000000000000AA");
        rows[0].QuerySelector("[data-testid='captcha-provider-status']")!.TextContent.ShouldContain("Sign-in");
        rows[1].QuerySelector("[data-testid='captcha-provider-status']")!.TextContent.ShouldContain("Off");
        Picker(page, "Captcha on the sign-in").Value.ShouldBe(Main.Id.ToString());
        Picker(page, "Captcha on the registration").Value.ShouldBe(string.Empty);
        page.Find("[data-testid='captcha-recovery']").TextContent.ShouldContain("Coworkee__Captcha__Disabled");
        page.FindAll("[data-testid='captcha-fail-open-warning']").ShouldBeEmpty();

        await page.InvokeAsync(() => Picker(page, "Captcha on the registration").ValueChanged.InvokeAsync(Spare.Id.ToString()));
        Input(page, "Let forms pass while the captcha cannot be checked").Change(true);
        page.Find("[data-testid='captcha-fail-open-warning']");
        page.Find("[data-testid='captcha-providers'] tbody tr").QuerySelector("[data-testid='captcha-provider-status']")!.TextContent.ShouldContain("Sign-in");
        await page.Find("[data-testid='sign-in-save']").ClickAsync(new());

        await Api.Received(1).SetSettingsAsync(SettingScope.Global, Arg.Is<IReadOnlyDictionary<string, string?>>(c =>
            c.Count == 2 && c[CaptchaSettings.Registration] == Spare.Id.ToString() && c[CaptchaSettings.FailOpen] == "true"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task The_widget_captcha_choice_is_shown_and_saved()
    {
        CaptchaSetup(widgets: true);
        var page = RenderPage();
        page.WaitForAssertion(() => Tabs(page).ShouldContain("Captcha"));
        Open(page, "Captcha");

        Picker(page, "Captcha on web components").Value.ShouldBe(string.Empty);
        page.Find("[data-setting='Captcha.Widgets']").TextContent.ShouldContain("Anonymous web components on other sites ask for it before they send a form.");

        await page.InvokeAsync(() => Picker(page, "Captcha on web components").ValueChanged.InvokeAsync(Main.Id.ToString()));
        page.Find("[data-testid='captcha-providers'] tbody tr").QuerySelector("[data-testid='captcha-provider-status']")!.TextContent.ShouldContain("Web components");
        await page.Find("[data-testid='sign-in-save']").ClickAsync(new());

        await Api.Received(1).SetSettingsAsync(SettingScope.Global, Arg.Is<IReadOnlyDictionary<string, string?>>(c =>
            c.Count == 1 && c[CaptchaSettings.Widgets] == Main.Id.ToString()), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Without_the_widget_setting_there_is_no_widget_choice()
    {
        CaptchaSetup();
        var page = RenderPage();
        page.WaitForAssertion(() => Tabs(page).ShouldContain("Captcha"));
        Open(page, "Captcha");

        page.FindComponents<MudSelect<string>>().Select(s => s.Instance.Label).ShouldNotContain("Captcha on web components");
    }

    [Fact]
    public void A_stored_choice_whose_provider_is_gone_shows_as_deleted_and_none_is_offered()
    {
        CaptchaSetup(signIn: Guid.NewGuid().ToString());
        var page = RenderPage();
        page.WaitForAssertion(() => Tabs(page).ShouldContain("Captcha"));
        Open(page, "Captcha");

        Picker(page, "Captcha on the sign-in").ToStringFunc!(Picker(page, "Captcha on the sign-in").Value).ShouldBe("Deleted provider");
        Picker(page, "Captcha on the sign-in").ToStringFunc!(string.Empty).ShouldBe("None");
    }

    [Fact]
    public void Another_organisation_gets_no_captcha_tab_and_never_asks_for_the_providers()
    {
        CaptchaSetup();

        var page = RenderPage(system: false);

        page.WaitForAssertion(() => Tabs(page).ShouldBe(["Security"]));
        Captchas.DidNotReceiveWithAnyArgs().GetProvidersAsync(default);
    }

    [Fact]
    public void Without_the_providers_api_the_captcha_tab_stays_away()
    {
        CaptchaSetup();
        Captchas.GetProvidersAsync(default).ThrowsAsyncForAnyArgs(new Api.ApiException(403, "captcha.global_forbidden", null));

        var page = RenderPage();

        page.WaitForAssertion(() => Tabs(page).ShouldContain("Security"));
        Tabs(page).ShouldNotContain("Captcha");
    }

    [Fact]
    public async Task A_provider_changed_by_another_administrator_shows_at_once()
    {
        CaptchaSetup();
        var page = RenderPage();
        page.WaitForAssertion(() => Tabs(page).ShouldContain("Captcha"));
        Open(page, "Captcha");
        Captchas.GetProvidersAsync(default).ReturnsForAnyArgs([Main, Spare, Main with { Id = Guid.NewGuid(), Name = "Third" }]);

        await page.InvokeAsync(() => Services.GetRequiredService<FakeRealtimeConnection>().Push(SettingTopics.Global));

        page.WaitForAssertion(() => page.FindAll("[data-testid='captcha-provider-name']").Select(n => n.TextContent).ShouldBe(["Main", "Spare", "Third"]));
    }

    [Fact]
    public async Task Deleting_a_provider_in_use_says_why_it_cannot_go()
    {
        CaptchaSetup();
        Captchas.DeleteAsync(Main.Id, Arg.Any<CancellationToken>()).ThrowsAsync(new Api.ApiException(409, "captcha.provider_in_use", null));
        var dialogs = Render<MudDialogProvider>();
        Render<MudSnackbarProvider>();
        var page = RenderPage();
        page.WaitForAssertion(() => Tabs(page).ShouldContain("Captcha"));
        Open(page, "Captcha");

        var deleting = page.InvokeAsync(() => page.Find("[data-testid='captcha-provider-delete']").ClickAsync(new()));
        dialogs.WaitForAssertion(() => dialogs.FindAll("button").Any(b => b.TextContent.Trim() == "Delete").ShouldBeTrue());
        await dialogs.InvokeAsync(() => dialogs.FindAll("button").Last(b => b.TextContent.Trim() == "Delete").ClickAsync(new()));
        await deleting;

        await Captchas.Received(1).DeleteAsync(Main.Id, Arg.Any<CancellationToken>());
        Services.GetRequiredService<ISnackbar>().ShownSnackbars.ShouldContain(s =>
            s.Message == "The sign-in, the registration or the web components use Main. Choose another provider there, save, then delete it.");
    }

    [Fact]
    public async Task A_new_provider_is_saved_with_its_secret_and_can_be_tested_once_saved()
    {
        CaptchaSetup();
        Captchas.SaveAsync(null, Arg.Any<CaptchaProviderRequest>(), Arg.Any<CancellationToken>()).Returns(Guid.NewGuid());
        var dialogs = Render<MudDialogProvider>();
        var page = RenderPage();
        page.WaitForAssertion(() => Tabs(page).ShouldContain("Captcha"));
        Open(page, "Captcha");

        var adding = page.InvokeAsync(() => page.Find("[data-testid='captcha-add']").ClickAsync(new()));
        dialogs.WaitForAssertion(() => dialogs.Find("[data-testid='captcha-provider-dialog']"));
        dialogs.Find("[data-testid='captcha-test-save-first']").TextContent.ShouldContain("Save the provider first");
        dialogs.Find("[data-testid='captcha-save']").HasAttribute("disabled").ShouldBeTrue();
        Field(dialogs, "captcha-name").Input("Registration");
        await dialogs.InvokeAsync(() => dialogs.FindComponent<MudSelect<CaptchaProviderType>>().Instance.ValueChanged.InvokeAsync(CaptchaProviderType.ReCaptchaV3));
        Field(dialogs, "captcha-site-key").Input(" site-v3 ");
        dialogs.Find("input[data-testid='captcha-secret']").Input("secret-v3");
        Field(dialogs, "captcha-threshold").Change("0.7");
        await dialogs.InvokeAsync(() => dialogs.Find("[data-testid='captcha-save']").ClickAsync(new()));
        await adding;

        await Captchas.Received(1).SaveAsync(null, Arg.Is<CaptchaProviderRequest>(r => r.Name == "Registration" && r.Type == CaptchaProviderType.ReCaptchaV3
            && r.SiteKey == "site-v3" && r.SecretKey == "secret-v3" && r.ScoreThreshold == 0.7 && r.Enabled), Arg.Any<CancellationToken>());
        await Captchas.Received(2).GetProvidersAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task The_self_hosted_proof_of_work_asks_for_no_keys_only_the_difficulty()
    {
        CaptchaSetup();
        Captchas.SaveAsync(null, Arg.Any<CaptchaProviderRequest>(), Arg.Any<CancellationToken>()).Returns(Guid.NewGuid());
        var dialogs = Render<MudDialogProvider>();
        var page = RenderPage();
        page.WaitForAssertion(() => Tabs(page).ShouldContain("Captcha"));
        Open(page, "Captcha");

        var adding = page.InvokeAsync(() => page.Find("[data-testid='captcha-add']").ClickAsync(new()));
        dialogs.WaitForAssertion(() => dialogs.Find("[data-testid='captcha-provider-dialog']"));
        Field(dialogs, "captcha-name").Input("Own");
        await dialogs.InvokeAsync(() => dialogs.FindComponent<MudSelect<CaptchaProviderType>>().Instance.ValueChanged.InvokeAsync(CaptchaProviderType.ProofOfWork));
        dialogs.FindAll("[data-testid='captcha-site-key']").ShouldBeEmpty();
        dialogs.FindAll("[data-testid='captcha-secret'], input[data-testid='captcha-secret']").ShouldBeEmpty();
        dialogs.Find("[data-testid='captcha-self-hosted']").TextContent.ShouldContain("no third party and no keys");
        Field(dialogs, "captcha-difficulty").GetAttribute("placeholder").ShouldBe(CaptchaSettings.DefaultDifficulty.ToString("N0", System.Globalization.CultureInfo.CurrentCulture));
        // the default is enough to save
        dialogs.Find("[data-testid='captcha-save']").HasAttribute("disabled").ShouldBeFalse();
        Field(dialogs, "captcha-difficulty").Change("50000");
        await dialogs.InvokeAsync(() => dialogs.Find("[data-testid='captcha-save']").ClickAsync(new()));
        await adding;

        await Captchas.Received(1).SaveAsync(null, Arg.Is<CaptchaProviderRequest>(r => r.Name == "Own" && r.Type == CaptchaProviderType.ProofOfWork
            && r.SiteKey == "" && r.SecretKey == null && r.ScoreThreshold == null && r.Difficulty == 50_000 && r.Enabled), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_stored_proof_of_work_shows_as_self_hosted_and_its_test_names_the_configuration()
    {
        var own = new CaptchaProviderDto(Guid.Parse("0193a000-0000-7000-8000-000000000003"), "Own", CaptchaProviderType.ProofOfWork, "", true, null, true, 50_000);
        CaptchaSetup();
        Captchas.GetProvidersAsync(default).ReturnsForAnyArgs([own]);
        Captchas.TestAsync(own.Id, "pow-token", Arg.Any<CancellationToken>()).Returns(new CaptchaTestResultDto(true, null, null));
        var dialogs = Render<MudDialogProvider>();
        var page = RenderPage();
        page.WaitForAssertion(() => Tabs(page).ShouldContain("Captcha"));
        Open(page, "Captcha");

        var row = page.Find("[data-testid='captcha-providers'] tbody tr");
        row.TextContent.ShouldContain("Proof of work");
        row.TextContent.ShouldContain("Self-hosted");
        _ = page.InvokeAsync(() => page.Find("[data-testid='captcha-provider-test']").ClickAsync(new()));
        var src = dialogs.WaitForElement("[data-testid='captcha-test-frame']").GetAttribute("src")!;
        src.ShouldStartWith("/bff/captcha-test?type=ProofOfWork&siteKey=&theme=system");
        src.ShouldEndWith("&provider=0193a000-0000-7000-8000-000000000003");
        dialogs.FindComponent<MudNumericField<int?>>().Instance.Value.ShouldBe(50_000);
        await dialogs.InvokeAsync(() => dialogs.FindComponent<CaptchaProviderDialog>().Instance.CaptchaAnswered("pow-token"));

        dialogs.WaitForElement("[data-testid='captcha-test-result']").GetAttribute("data-result").ShouldBe("passed");
    }

    [Fact]
    public async Task Another_provider_type_needs_its_own_secret_key_and_a_kept_secret_is_never_sent()
    {
        CaptchaSetup();
        var dialogs = Render<MudDialogProvider>();
        var page = RenderPage();
        page.WaitForAssertion(() => Tabs(page).ShouldContain("Captcha"));
        Open(page, "Captcha");

        var editing = page.InvokeAsync(() => page.Find("[data-testid='captcha-providers'] tbody tr").Click());
        dialogs.WaitForAssertion(() => dialogs.Find("[data-testid='captcha-secret-stored']"));
        await dialogs.InvokeAsync(() => dialogs.FindComponent<MudSelect<CaptchaProviderType>>().Instance.ValueChanged.InvokeAsync(CaptchaProviderType.HCaptcha));
        dialogs.FindAll("[data-testid='captcha-secret-stored']").ShouldBeEmpty();
        dialogs.Find("[data-testid='captcha-provider-dialog']").TextContent.ShouldContain("Another provider type needs its own secret key.");
        dialogs.Find("[data-testid='captcha-save']").HasAttribute("disabled").ShouldBeTrue();

        await dialogs.InvokeAsync(() => dialogs.FindComponent<MudSelect<CaptchaProviderType>>().Instance.ValueChanged.InvokeAsync(CaptchaProviderType.Turnstile));
        Field(dialogs, "captcha-name").Input("Main sign-in");
        await dialogs.InvokeAsync(() => dialogs.Find("[data-testid='captcha-save']").ClickAsync(new()));
        await editing;

        await Captchas.Received(1).SaveAsync(Main.Id, Arg.Is<CaptchaProviderRequest>(r => r.Name == "Main sign-in" && r.SecretKey == null && r.Type == CaptchaProviderType.Turnstile),
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(true, null, null, "passed", "The provider accepted the token; sign-ins with this captcha work.")]
    [InlineData(true, null, 0.9, "passed", "The provider accepted the token with the score 0.9.")]
    [InlineData(false, CaptchaFailures.Rejected, null, "rejected", "The provider refused the token: it expired, was used before or belongs to another site key.")]
    [InlineData(false, CaptchaFailures.LowScore, 0.1, "rejected", "The score 0.1 is below the minimum score.")]
    [InlineData(false, CaptchaFailures.Misconfigured, null, "misconfigured", "The provider refuses the configuration: check the secret key and that the site key belongs to it.")]
    [InlineData(false, CaptchaFailures.Unavailable, null, "unavailable", "The provider did not answer within 5 seconds.")]
    public async Task The_test_frames_the_widget_of_the_auth_server_and_shows_the_providers_verdict(bool succeeded, string? failure, double? score, string kind, string text)
    {
        CaptchaSetup();
        Captchas.TestAsync(Main.Id, "solved-token", Arg.Any<CancellationToken>()).Returns(new CaptchaTestResultDto(succeeded, failure, score));
        var dialogs = Render<MudDialogProvider>();
        var page = RenderPage();
        page.WaitForAssertion(() => Tabs(page).ShouldContain("Captcha"));
        Open(page, "Captcha");

        _ = page.InvokeAsync(() => page.Find("[data-testid='captcha-provider-test']").ClickAsync(new()));
        var frame = dialogs.WaitForElement("[data-testid='captcha-test-frame']");
        var src = frame.GetAttribute("src")!;
        src.ShouldStartWith("/bff/captcha-test?type=Turnstile&siteKey=1x00000000000000000000AA&theme=system&ui-culture=");
        src.ShouldContain("&origin=http%3A%2F%2Flocalhost");
        JSInterop.VerifyInvoke("onCaptchaToken");

        await dialogs.InvokeAsync(() => dialogs.FindComponent<CaptchaProviderDialog>().Instance.CaptchaAnswered("solved-token"));

        var result = dialogs.WaitForElement("[data-testid='captcha-test-result']");
        result.GetAttribute("data-result").ShouldBe(kind);
        result.TextContent.ShouldContain(text);
        await Captchas.Received(1).TestAsync(Main.Id, "solved-token", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_v3_widget_without_a_token_points_at_the_site_key_and_calls_no_test()
    {
        CaptchaSetup();
        Captchas.GetProvidersAsync(default).ReturnsForAnyArgs([Main with { Type = CaptchaProviderType.ReCaptchaV3 }]);
        var dialogs = Render<MudDialogProvider>();
        var page = RenderPage();
        page.WaitForAssertion(() => Tabs(page).ShouldContain("Captcha"));
        Open(page, "Captcha");

        _ = page.InvokeAsync(() => page.Find("[data-testid='captcha-provider-test']").ClickAsync(new()));
        dialogs.WaitForElement("[data-testid='captcha-test-frame']");
        await dialogs.InvokeAsync(() => dialogs.FindComponent<CaptchaProviderDialog>().Instance.CaptchaAnswered(null));

        dialogs.WaitForElement("[data-testid='captcha-test-result']").GetAttribute("data-result").ShouldBe("no-token");
        await Captchas.DidNotReceiveWithAnyArgs().TestAsync(default, default!, default);
    }

    private void CaptchaSetup(string? signIn = null, bool widgets = false)
    {
        SettingScope[] both = [SettingScope.Global, SettingScope.Tenant];
        Api.GetSettingDefinitionsAsync(false, Arg.Any<CancellationToken>()).Returns(
        [
            new SettingGroupDto("Security", "Sign-in security", [new(AuthSettings.MaxSessionsPerUser, "Sessions per user", null, SettingType.Int, "0", both, null)]),
            new SettingGroupDto("Captcha", "Captcha",
            [
                new(CaptchaSettings.SignIn, "Captcha on the sign-in", null, SettingType.String, string.Empty, both, null),
                new(CaptchaSettings.Registration, "Captcha on the registration", null, SettingType.String, string.Empty, both, null),
                .. widgets ? [new SettingDefinitionDto(CaptchaSettings.Widgets, "Captcha on web components", null, SettingType.String, string.Empty, Global, null)] : Array.Empty<SettingDefinitionDto>(),
                new(CaptchaSettings.FailOpen, "Let forms pass while the captcha cannot be checked", null, SettingType.Bool, "false", Global, null),
                new(CaptchaSettings.Providers, "Captcha providers", null, SettingType.Secret, null, Global, null),
            ], "/admin/sign-in"),
        ]);
        Api.GetSettingsAsync(Arg.Any<SettingScope>(), Arg.Any<CancellationToken>()).Returns(
        [
            new SettingValueDto(CaptchaSettings.SignIn, signIn ?? Main.Id.ToString(), true),
            new SettingValueDto(CaptchaSettings.Providers, null, true),
        ]);
        Captchas.GetProvidersAsync(default).ReturnsForAnyArgs([Main, Spare]);
    }

    private static MudSelect<string> Picker(IRenderedComponent<SignInConfiguration> page, string label) =>
        page.FindComponents<MudSelect<string>>().Single(s => s.Instance.Label == label).Instance;

    private static AngleSharp.Dom.IElement Field(IRenderedComponent<MudDialogProvider> dialogs, string testId) =>
        dialogs.Find($"input[data-testid='{testId}'], [data-testid='{testId}'] input");
}
