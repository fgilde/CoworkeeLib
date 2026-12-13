using System.Net;
using System.Text.RegularExpressions;
using AspNet.Security.OAuth.Apple;
using AspNet.Security.OAuth.Discord;
using AspNet.Security.OAuth.GitHub;
using Coworkee.AuthServer.External;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Identity;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.AuthServer.Tests;

public sealed partial class OAuthProviderTests(AuthApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Dictionary<string, ExternalProviderOptions> Providers =>
        app.App.Services.GetRequiredService<IOptionsMonitor<AuthServerOptions>>().CurrentValue.External.Providers;

    private IServiceProvider Services => app.App.Services;

    private async Task<T> WithProviderAsync<T>(string scheme, ExternalLoginOptions added, Func<Task<T>> check)
    {
        Providers[scheme] = added.Providers[scheme];
        try
        {
            await ForgetAsync();
            return await check();
        }
        finally
        {
            Providers.Remove(scheme);
            await ForgetAsync();
        }
    }

    [Fact]
    public async Task GitHub_options_follow_the_stored_provider()
    {
        var o = await WithProviderAsync("github", new ExternalLoginOptions().AddGitHub("gh-id", "gh-secret"), async () =>
        {
            using var browser = app.Browser();
            (await browser.GetAsync("/Account/Login", Ct)).EnsureSuccessStatusCode();
            return Services.GetRequiredService<IOptionsMonitor<GitHubAuthenticationOptions>>().Get("github");
        });

        o.ClientId.ShouldBe("gh-id");
        o.ClientSecret.ShouldBe("gh-secret");
        o.Scope.ShouldBe(["read:user", "user:email"], ignoreOrder: true);
        o.CallbackPath.ToString().ShouldBe("/signin-github");
        o.SignInScheme.ShouldBe("Identity.External");
    }

    [Fact]
    public async Task Discord_maps_its_verified_flag()
    {
        var o = await WithProviderAsync("discord", new ExternalLoginOptions().AddDiscord("d-id", "d-secret"), async () =>
        {
            using var browser = app.Browser();
            (await browser.GetAsync("/Account/Login", Ct)).EnsureSuccessStatusCode();
            return Services.GetRequiredService<IOptionsMonitor<DiscordAuthenticationOptions>>().Get("discord");
        });

        o.ClaimActions.ShouldContain(a => a.ClaimType == "email_verified");
        o.Scope.ShouldBe(["identify", "email"], ignoreOrder: true);
    }

    [Fact]
    public async Task Apple_signs_its_client_secret_with_the_stored_key()
    {
        var o = await WithProviderAsync("apple", new ExternalLoginOptions().AddApple("com.example.web", "TEAM123456", "KEY1234567", "-----BEGIN PRIVATE KEY-----pem"), async () =>
        {
            using var browser = app.Browser();
            (await browser.GetAsync("/Account/Login", Ct)).EnsureSuccessStatusCode();
            return Services.GetRequiredService<IOptionsMonitor<AppleAuthenticationOptions>>().Get("apple");
        });

        o.GenerateClientSecret.ShouldBeTrue();
        o.ClientId.ShouldBe("com.example.web");
        o.TeamId.ShouldBe("TEAM123456");
        o.KeyId.ShouldBe("KEY1234567");
        o.PrivateKey!("kid", Ct).Result.ToString().ShouldBe("-----BEGIN PRIVATE KEY-----pem");
        o.Scope.ShouldBe(["name", "email"], ignoreOrder: true);
    }

    [Fact]
    public async Task A_ui_github_provider_redirects_to_github_and_the_policy_allows_it()
    {
        var request = new SignInProviderRequest("github", ExternalProviderType.GitHub, null, null, null, null, null, null, null, null, null, null, null, null, false)
            with { DisplayName = "GitHub", ClientId = "gh-id", ClientSecret = "gh-secret" };
        (await OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId, new CreateSignInProvider(request))).IsSuccess.ShouldBeTrue();

        using var browser = app.Browser();
        var page = await browser.GetStringAsync("/Account/Login", Ct);
        page.ShouldContain("data-provider=\"github\"");
        using var challenge = await browser.PostAsync("/Account/Login?handler=External", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["provider"] = "github",
            ["__RequestVerificationToken"] = Antiforgery().Match(page).Groups[1].Value,
        }), Ct);

        challenge.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        challenge.Headers.Location!.Host.ShouldBe("github.com");
        using var response = await browser.GetAsync("/Account/Login", Ct);
        response.Headers.GetValues("Content-Security-Policy").Single().ShouldContain("https://github.com");
    }

    [Fact]
    public async Task The_api_host_offers_oauth_types_only_with_the_module()
    {
        var types = (await OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId, new GetSignInProviders())).Value.Types;

        types.ShouldContain(ExternalProviderType.GitHub);
        types.ShouldContain(ExternalProviderType.Apple);
    }

    private async Task ForgetAsync() => await Services.GetRequiredService<HybridCache>().RemoveByTagAsync(ExternalSchemes.CacheTag, Ct);

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex Antiforgery();
}
