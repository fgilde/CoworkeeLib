using Bunit;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Pages.Admin;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Identity;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Coworkee.Client.Blazor.Tests;

[Collection(nameof(LocalizationTests))]
public sealed class SignInProviderDialogTests : ClientTestBase
{
    // the types of a host without Coworkee.Auth.OAuth: Apple, GitHub, Spotify and Discord need it
    private static readonly ExternalProviderType[] WithoutOAuth = [.. ExternalProviderBrands.All.Where(b => !b.NeedsOAuthPackage).Select(b => b.Type)];

    private static readonly SignInProviderDto Google = new(Guid.CreateVersion7(), "google", ExternalProviderType.Google, SignInProviderSource.Ui, "Google", null, null, 0, null,
        null, "client", true, null, null, null, null, [], false, "https://auth.test/signin-google");

    private static readonly SignInProviderDto CodeKeycloak = new(Guid.CreateVersion7(), "keycloak", ExternalProviderType.Keycloak, SignInProviderSource.Code, "Keycloak", null,
        "Company", 1, null, "https://kc.test/realms/main", "app", true, null, null, null, null, ["openid"], false, "https://auth.test/signin-keycloak");

    private IRenderedComponent<MudDialogProvider> _dialogs = null!;

    [Fact]
    public void The_gallery_offers_every_type_and_disables_those_without_their_package()
    {
        _ = Show(null);

        var tiles = _dialogs.FindAll("[data-testid='sign-in-provider-gallery'] [data-type]");
        tiles.Select(t => t.GetAttribute("data-type")).ShouldBe(Enum.GetNames<ExternalProviderType>(), ignoreOrder: true);
        var github = Tile(nameof(ExternalProviderType.GitHub));
        github.HasAttribute("disabled").ShouldBeTrue();
        github.TextContent.ShouldContain("Needs the package Coworkee.Auth.OAuth on the auth server");
        Tile(nameof(ExternalProviderType.Google)).HasAttribute("disabled").ShouldBeFalse();
        Tile(nameof(ExternalProviderType.Google)).TextContent.ShouldNotContain("Needs the package");
        Save().HasAttribute("disabled").ShouldBeTrue();
    }

    [Fact]
    public void Entra_id_asks_for_the_tenant_and_shows_its_callback_and_how_to()
    {
        _ = Show(null);

        Tile(nameof(ExternalProviderType.EntraId)).Click();

        Field(ExternalProviderFields.TenantId).ShouldNotBeNull();
        Field("scheme").GetAttribute("value").ShouldBe("entraid");
        _dialogs.Find("[data-testid='sign-in-provider-callback']").TextContent.ShouldContain("https://auth.test/signin-entraid");
        var howTo = _dialogs.Find("[data-testid='sign-in-provider-how-to']");
        howTo.GetAttribute("href").ShouldBe(ExternalProviderBrands.For(ExternalProviderType.EntraId).HowToUrl);
        howTo.GetAttribute("target").ShouldBe("_blank");
        howTo.GetAttribute("rel")!.ShouldContain("noopener");
        // the callback follows the scheme
        Field("scheme").Input("entra-main");
        _dialogs.Find("[data-testid='sign-in-provider-callback']").TextContent.ShouldContain("https://auth.test/signin-entra-main");
    }

    [Fact]
    public async Task Saving_a_new_provider_sends_the_fields()
    {
        SignInProviders.CreateAsync(Arg.Any<SignInProviderRequest>(), Arg.Any<CancellationToken>()).Returns(Google);
        var saved = Show(null);

        Tile(nameof(ExternalProviderType.Google)).Click();
        Field(ExternalProviderFields.ClientId).Input(" client-1 ");
        Save().HasAttribute("disabled").ShouldBeTrue();
        Field(ExternalProviderFields.ClientSecret).GetAttribute("type").ShouldBe("password");
        Field(ExternalProviderFields.ClientSecret).Input("s");
        Field("trust-email").Change(true);
        await _dialogs.InvokeAsync(() => Save().ClickAsync(new()));

        (await saved).ShouldBeTrue();
        await SignInProviders.Received(1).CreateAsync(Arg.Is<SignInProviderRequest>(r => r.Type == ExternalProviderType.Google && r.Scheme == "google"
            && r.ClientId == "client-1" && r.ClientSecret == "s" && r.TrustEmail && r.Authority == null && r.DisplayName == null), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_saved_secret_shows_masked_and_empty_keeps_it()
    {
        SignInProviders.UpdateAsync(Google.Id, Arg.Any<SignInProviderRequest>(), Arg.Any<CancellationToken>()).Returns(Google);
        var saved = Show(Google);

        _dialogs.FindAll("[data-testid='sign-in-provider-gallery']").ShouldBeEmpty();
        Field(ExternalProviderFields.ClientSecret).GetAttribute("placeholder").ShouldBe("••••");
        Field(ExternalProviderFields.ClientSecret).GetAttribute("value").ShouldBeNullOrEmpty();
        Save().HasAttribute("disabled").ShouldBeTrue();
        Field("name").Input("Google Workspace");
        await _dialogs.InvokeAsync(() => Save().ClickAsync(new()));

        (await saved).ShouldBeTrue();
        await SignInProviders.Received(1).UpdateAsync(Google.Id, Arg.Is<SignInProviderRequest>(r => r.ClientSecret == null && r.ClientId == "client"
            && r.DisplayName == "Google Workspace" && r.Scheme == "google"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Another_client_needs_the_secret_again()
    {
        _ = Show(Google);

        Field(ExternalProviderFields.ClientId).Input("other-client");

        Dialog().TextContent.ShouldContain("The address or client changed: enter the secret again.");
        Save().HasAttribute("disabled").ShouldBeTrue();
        Field(ExternalProviderFields.ClientSecret).Input("new-secret");
        Save().HasAttribute("disabled").ShouldBeFalse();
    }

    [Fact]
    public async Task Server_validation_errors_show_on_their_fields()
    {
        SignInProviders.UpdateAsync(Google.Id, Arg.Any<SignInProviderRequest>(), Arg.Any<CancellationToken>()).ThrowsAsync(new Blazor.Api.ApiException(400, null,
            new Dictionary<string, string[]> { ["Provider.ClientSecret"] = ["Enter the ClientSecret again: the provider's address or client changed."], ["Other"] = ["Something else."] }));
        var saved = Show(Google);

        Field("name").Input("Google Workspace");
        await _dialogs.InvokeAsync(() => Save().ClickAsync(new()));

        _dialogs.WaitForAssertion(() => _dialogs.Find($"[data-field='{ExternalProviderFields.ClientSecret}']").TextContent
            .ShouldContain("Enter the ClientSecret again: the provider's address or client changed."));
        _dialogs.Find("[data-testid='sign-in-provider-problem']").TextContent.ShouldContain("Something else.");
        saved.IsCompleted.ShouldBeFalse();
    }

    [Fact]
    public async Task Code_providers_only_change_their_label()
    {
        SignInProviders.SetLabelAsync(CodeKeycloak.Id, Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(CodeKeycloak);
        var saved = Show(CodeKeycloak);

        Dialog().TextContent.ShouldContain("Set in the code or configuration of the app");
        foreach (var name in new[] { "scheme", "name", ExternalProviderFields.Authority, ExternalProviderFields.ClientId, ExternalProviderFields.ClientSecret, ExternalProviderFields.Scopes, "trust-email" })
        {
            Field(name).HasAttribute("disabled").ShouldBeTrue(name);
        }

        Field(ExternalProviderFields.Authority).GetAttribute("value").ShouldBe("https://kc.test/realms/main");
        Field("label").HasAttribute("disabled").ShouldBeFalse();
        Field("label").Input("Company login");
        await _dialogs.InvokeAsync(() => Save().ClickAsync(new()));

        (await saved).ShouldBeTrue();
        await SignInProviders.Received(1).SetLabelAsync(CodeKeycloak.Id, "Company login", Arg.Any<CancellationToken>());
        await SignInProviders.DidNotReceiveWithAnyArgs().UpdateAsync(default, default!, Xunit.TestContext.Current.CancellationToken);
    }

    [Fact]
    public void The_scheme_cannot_change_after_creation()
    {
        _ = Show(Google);
        Field("scheme").HasAttribute("disabled").ShouldBeTrue();
        Field("scheme").GetAttribute("value").ShouldBe("google");
    }

    [Fact]
    public void A_taken_or_invalid_scheme_is_named_before_saving()
    {
        _ = Show(null, taken: ["google", SignInMethodKeys.Password]);

        Tile(nameof(ExternalProviderType.Google)).Click();
        Field(ExternalProviderFields.ClientId).Input("client");
        Field(ExternalProviderFields.ClientSecret).Input("s");

        Dialog().TextContent.ShouldContain("Another sign-in method uses this scheme.");
        Save().HasAttribute("disabled").ShouldBeTrue();
        Field("scheme").Input("password");
        Dialog().TextContent.ShouldContain("Another sign-in method uses this scheme.");
        Field("scheme").Input("1google");
        Dialog().TextContent.ShouldContain("Lower case letters, digits and hyphens, starting with a letter; 2 to 50 characters.");
        Field("scheme").Input("google-work");
        Save().HasAttribute("disabled").ShouldBeFalse();
    }

    [Fact]
    public async Task Test_opens_the_auth_servers_test_page()
    {
        _ = Show(Google);

        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-testid='sign-in-provider-test']").ClickAsync(new()));

        var open = JSInterop.VerifyInvoke("open");
        open.Arguments.ShouldBe(["https://auth.test/Account/TestProvider?scheme=google", "_blank", "popup,width=520,height=720"]);
    }

    [Fact]
    public void A_new_provider_cannot_be_tested_before_it_is_saved()
    {
        _ = Show(null);
        Tile(nameof(ExternalProviderType.Google)).Click();

        _dialogs.FindAll("[data-testid='sign-in-provider-test']").ShouldBeEmpty();
    }

    private Task<bool> Show(SignInProviderDto? provider, IReadOnlyList<string>? taken = null)
    {
        _dialogs = Render<MudDialogProvider>();
        var showing = _dialogs.InvokeAsync(() => SignInProviderDialog.ShowAsync(Services.GetRequiredService<IDialogService>(), Services.GetRequiredService<CoworkeeLocalizer>(),
            provider, WithoutOAuth, "https://auth.test", taken ?? [SignInMethodKeys.Password]));
        _dialogs.WaitForAssertion(() => Dialog());
        return showing;
    }

    private AngleSharp.Dom.IElement Dialog() => _dialogs.Find("[data-testid='sign-in-provider-dialog']");

    private AngleSharp.Dom.IElement Save() => _dialogs.Find("[data-testid='sign-in-provider-save']");

    private AngleSharp.Dom.IElement Tile(string type) => _dialogs.Find($"[data-testid='sign-in-provider-gallery'] [data-type='{type}']");

    private AngleSharp.Dom.IElement Field(string name) =>
        _dialogs.Find($"[data-field='{name}'] input, [data-field='{name}'] textarea");
}
