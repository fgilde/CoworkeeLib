using System.Text.Json;
using Coworkee.AuthServer.External;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Theming;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.AuthServer.Tests;

public sealed class ProviderButtonsTests(AuthApp app) : IAsyncLifetime
{
    private const string KeycloakButton = "<button type=\"submit\" name=\"provider\" value=\"keycloak\" data-provider=\"keycloak\">Sign in with Keycloak</button>";

    private AuthServerOptions Options => app.App.Services.GetRequiredService<IOptionsMonitor<AuthServerOptions>>().CurrentValue;

    private ExternalProviderOptions Keycloak => Options.External.Providers["keycloak"];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await app.SetupAsync();
        Keycloak.Type = ExternalProviderType.Keycloak;
        await ForgetAsync();
    }

    public async ValueTask DisposeAsync()
    {
        Options.Design = new SignInDesign();
        Keycloak.Type = ExternalProviderType.OpenIdConnect;
        Keycloak.IconUrl = null;
        Keycloak.ButtonLabel = null;
        Options.External.Providers.Remove("google");
        Options.External.Providers.Remove("spotify");
        await ForgetAsync();
    }

    [Fact]
    public async Task Text_and_neutral_set_explicitly_render_todays_markup()
    {
        Options.Design = new SignInDesign { ProviderButtons = ProviderButtons.Text, ProviderButtonColors = ProviderButtonColors.Neutral };

        var page = await LoginAsync();

        page.ShouldContain(KeycloakButton);
        page.ShouldNotContain("provider-icon");
    }

    [Fact]
    public async Task Brand_colours_follow_the_brand_rules_of_google_and_spotify()
    {
        Options.External.Providers["google"] = new ExternalLoginOptions().AddGoogle("id", "secret").Providers["google"];
        Options.External.Providers["spotify"] = new ExternalLoginOptions().AddSpotify("id", "secret").Providers["spotify"];
        Options.Design = new SignInDesign { ProviderButtons = ProviderButtons.IconAndText, ProviderButtonColors = ProviderButtonColors.Brand };
        await ForgetAsync();

        var page = await LoginAsync();

        page.ShouldContain("data-provider=\"google\" class=\"brand brand-light\" style=\"--provider-brand: #4285F4\"><svg class=\"provider-icon\"");
        page.ShouldContain("data-provider=\"spotify\" class=\"brand brand-ink\" style=\"--provider-brand: #1ED760\"><svg class=\"provider-icon\"");
        page.ShouldContain("data-provider=\"keycloak\" class=\"brand\" style=\"--provider-brand: #4D4D4D\"><svg class=\"provider-icon\"");
        page.ShouldContain("</svg>Sign in with Keycloak</button>");
    }

    [Fact]
    public async Task Icon_only_shows_an_own_icon_as_image()
    {
        Keycloak.IconUrl = "https://cdn.acme.test/i.svg";
        Options.Design = new SignInDesign { ProviderButtons = ProviderButtons.IconOnly };
        await ForgetAsync();

        var page = await LoginAsync();

        page.ShouldContain("class=\"icon-only\" aria-label=\"Sign in with Keycloak\" title=\"Sign in with Keycloak\"><img class=\"provider-icon\" src=\"https://cdn.acme.test/i.svg\" alt=\"\" /></button>");
    }

    [Fact]
    public async Task Unset_button_blocks_render_todays_markup()
    {
        var page = await LoginAsync();

        page.ShouldContain(KeycloakButton);
        page.ShouldNotContain("provider-icon");
        page.ShouldNotContain("icon-only");
    }

    [Fact]
    public async Task Icon_and_text_shows_the_brand_mark_before_the_label()
    {
        Options.External.Providers["google"] = new ExternalLoginOptions().AddGoogle("id", "secret").Providers["google"];
        Options.Design = new SignInDesign { ProviderButtons = ProviderButtons.IconAndText };
        await ForgetAsync();

        var page = await LoginAsync();

        page.ShouldContain($"data-provider=\"keycloak\"><svg class=\"provider-icon\" viewBox=\"0 0 24 24\" aria-hidden=\"true\"><path d=\"{ExternalProviderBrands.For(ExternalProviderType.Keycloak).IconPath}\"/></svg>Sign in with Keycloak</button>");
        page.ShouldContain($"<path d=\"{ExternalProviderBrands.For(ExternalProviderType.Google).IconPath}\"/>");
    }

    [Fact]
    public async Task Icon_only_keeps_the_label_for_screen_readers()
    {
        Options.Design = new SignInDesign { ProviderButtons = ProviderButtons.IconOnly };

        var page = await LoginAsync();

        page.ShouldContain("class=\"icon-only\"");
        page.ShouldContain("aria-label=\"Sign in with Keycloak\" title=\"Sign in with Keycloak\"");
        page.ShouldNotContain(">Sign in with Keycloak</button>");
    }

    [Fact]
    public async Task Icon_only_with_a_blank_label_names_the_provider_for_screen_readers()
    {
        Keycloak.ButtonLabel = "  ";
        Options.Design = new SignInDesign { ProviderButtons = ProviderButtons.IconOnly };
        await ForgetAsync();

        var page = await LoginAsync();

        page.ShouldContain("aria-label=\"Sign in with Keycloak\" title=\"Sign in with Keycloak\"");
    }

    [Fact]
    public async Task Brand_colours_set_the_brand_variable()
    {
        Options.Design = new SignInDesign { ProviderButtonColors = ProviderButtonColors.Brand };

        var page = await LoginAsync();

        page.ShouldContain("class=\"brand\" style=\"--provider-brand: #4D4D4D\"");
        page.ShouldNotContain("provider-icon");
    }

    [Fact]
    public void The_options_of_a_preview_and_of_a_named_design_reach_the_page()
    {
        var named = new NamedSignInDesign { Key = "icons", Name = "Icons", ProviderButtons = ProviderButtons.IconOnly };
        var design = new SignInDesign { Designs = [named] };

        AuthBrandingProvider.Checked(design.For("icons")).ProviderButtons.ShouldBe(ProviderButtons.IconOnly);
        AuthBrandingProvider.Checked(new SignInDesign { ProviderButtonColors = (ProviderButtonColors)99 }).ProviderButtonColors.ShouldBeNull();
        AuthBrandingProvider.Checked(JsonSerializer.Deserialize<SignInDesign>(JsonSerializer.Serialize(
                new SignInDesign { ProviderButtons = ProviderButtons.IconAndText, ProviderButtonColors = ProviderButtonColors.Brand }, JsonSerializerOptions.Web), JsonSerializerOptions.Web)!)
            .ShouldSatisfyAllConditions(d => d.ProviderButtons.ShouldBe(ProviderButtons.IconAndText), d => d.ProviderButtonColors.ShouldBe(ProviderButtonColors.Brand));
    }

    [Fact]
    public async Task An_own_icon_address_is_allowed_by_the_policy()
    {
        Keycloak.IconUrl = "https://cdn.acme.test/i.svg";
        Options.Design = new SignInDesign { ProviderButtons = ProviderButtons.IconAndText };
        await ForgetAsync();
        using var response = await app.Browser().GetAsync("/Account/Login", Ct);

        var page = await response.Content.ReadAsStringAsync(Ct);

        page.ShouldContain("<img class=\"provider-icon\" src=\"https://cdn.acme.test/i.svg\" alt=\"\" />");
        var policy = response.Headers.GetValues("Content-Security-Policy").Single();
        policy.ShouldContain("img-src 'self' data: https://cdn.acme.test");
        policy.ShouldContain("media-src 'self';");
    }

    private Task<string> LoginAsync() => app.Browser().GetStringAsync("/Account/Login", Ct);

    private async Task ForgetAsync()
    {
        var services = app.App.Services;
        await services.GetRequiredService<HybridCache>().RemoveByTagAsync(ExternalSchemes.CacheTag, Ct);
        await services.GetRequiredService<HybridCache>().RemoveAsync("coworkee:auth-branding", Ct);
    }
}
