using System.Net;
using System.Text.RegularExpressions;
using Coworkee.AuthServer.External;
using Coworkee.Contracts.Configuration;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.AuthServer.Tests;

public sealed partial class RuntimeSchemesTests(AuthApp app) : IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private IAuthenticationSchemeProvider Schemes => app.App.Services.GetRequiredService<IAuthenticationSchemeProvider>();

    private Dictionary<string, ExternalProviderOptions> Providers =>
        app.App.Services.GetRequiredService<IOptionsMonitor<AuthServerOptions>>().CurrentValue.External.Providers;

    [Fact]
    public async Task Configured_providers_are_registered_at_runtime()
    {
        (await app.Browser().GetAsync("/Account/Login", Ct)).EnsureSuccessStatusCode();

        (await Schemes.GetSchemeAsync("keycloak")).ShouldNotBeNull().HandlerType.ShouldBe(typeof(OpenIdConnectHandler));
    }

    [Fact]
    public async Task A_provider_added_to_the_options_is_registered_and_one_removed_is_gone()
    {
        Providers["google"] = new ExternalLoginOptions().AddGoogle("google-id", "google-secret").Providers["google"];
        try
        {
            await ForgetAsync();
            using var browser = app.Browser();
            var page = await browser.GetStringAsync("/Account/Login", Ct);

            (await Schemes.GetSchemeAsync("google")).ShouldNotBeNull();
            page.ShouldContain("data-provider=\"google\"");
            using var challenge = await PostExternalAsync(browser, page, "google");
            challenge.StatusCode.ShouldBe(HttpStatusCode.Redirect);
            challenge.Headers.Location!.Host.ShouldBe("accounts.google.com");
        }
        finally
        {
            Providers.Remove("google");
            await ForgetAsync();
        }

        using var after = app.Browser();
        var gone = await after.GetStringAsync("/Account/Login", Ct);
        (await Schemes.GetSchemeAsync("google")).ShouldBeNull();
        using var refused = await PostExternalAsync(after, gone, "google");
        refused.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task An_incomplete_provider_is_skipped()
    {
        Providers["entra"] = new() { Type = ExternalProviderType.EntraId, DisplayName = "Entra ID", ClientId = "id", ClientSecret = "secret" };
        try
        {
            await ForgetAsync();

            var page = await app.Browser().GetStringAsync("/Account/Login", Ct);

            (await Schemes.GetSchemeAsync("entra")).ShouldBeNull();
            page.ShouldNotContain("data-provider=\"entra\"");
            page.ShouldContain("data-provider=\"keycloak\"");
        }
        finally
        {
            Providers.Remove("entra");
            await ForgetAsync();
        }
    }

    [Fact]
    public async Task A_provider_named_like_another_scheme_of_the_app_is_never_offered_configured_or_removed()
    {
        var external = app.App.Services.GetRequiredService<ExternalSchemes>();
        Schemes.AddScheme(new AuthenticationScheme("taken", null, typeof(Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationHandler)));
        try
        {
            Providers["taken"] = new() { Authority = "http://taken.test/realms/demo", ClientId = "id", RequireHttpsMetadata = false };
            try
            {
                await ForgetAsync();

                var page = await app.Browser().GetStringAsync("/Account/Login", Ct);

                page.ShouldNotContain("data-provider=\"taken\"");
                external.Find("taken").ShouldBeNull();
                (await Schemes.GetSchemeAsync("taken"))!.HandlerType.ShouldBe(typeof(Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationHandler));
                app.Warnings.Messages.ShouldContain(m => m.Contains("taken") && m.Contains("another authentication scheme"));
            }
            finally
            {
                Providers.Remove("taken");
                await ForgetAsync();
            }

            (await app.Browser().GetAsync("/Account/Login", Ct)).EnsureSuccessStatusCode();
            (await Schemes.GetSchemeAsync("taken"))!.HandlerType.ShouldBe(typeof(Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationHandler));
        }
        finally
        {
            Schemes.RemoveScheme("taken");
        }
    }

    [Fact]
    public void Startup_fails_clearly_for_an_oauth_type_without_its_package()
    {
        var options = new AuthServerOptions();
        options.External.AddGitHub("id", "secret");

        var result = new ExternalProviderValidation(handlers: [new ExternalSchemeHandler(ExternalProviderType.OpenIdConnect, typeof(OpenIdConnectHandler), typeof(OpenIdConnectOptions))])
            .Validate(null, options);

        result.Failed.ShouldBeTrue();
        result.FailureMessage!.ShouldContain("Coworkee.Auth.OAuth");
    }

    [Fact]
    public void Startup_fails_clearly_for_a_scheme_that_is_no_sign_in_method_key()
    {
        var handlers = new[] { ExternalProviderType.OpenIdConnect, ExternalProviderType.Keycloak }
            .Select(type => new ExternalSchemeHandler(type, typeof(OpenIdConnectHandler), typeof(OpenIdConnectOptions))).ToList();
        var options = new AuthServerOptions();
        options.External.AddOpenIdConnect("Company", "https://id.test", "id", null);
        options.External.AddOpenIdConnect("password", "https://id.test", "id", null);
        options.External.AddOpenIdConnect("Off", "https://id.test", "id", null, p => p.Enabled = false);

        var result = new ExternalProviderValidation(handlers).Validate(null, options);

        result.Failures!.Count().ShouldBe(2);
        result.FailureMessage!.ShouldContain("'Company'");
        result.FailureMessage!.ShouldContain("'password'");
        new ExternalProviderValidation(handlers).Validate(null, new AuthServerOptions { External = new ExternalLoginOptions().AddKeycloak("keycloak", "https://id.test", "id", null) })
            .Succeeded.ShouldBeTrue();
    }

    [Fact]
    public void The_cache_entry_stays_out_of_the_distributed_cache() =>
        ExternalSchemes.Entry.Flags!.Value.HasFlag(HybridCacheEntryFlags.DisableDistributedCache).ShouldBeTrue();

    private async Task ForgetAsync() => await app.App.Services.GetRequiredService<HybridCache>().RemoveByTagAsync(ExternalSchemes.CacheTag, Ct);

    private static Task<HttpResponseMessage> PostExternalAsync(HttpClient browser, string page, string provider) =>
        browser.PostAsync("/Account/Login?handler=External", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["provider"] = provider,
            ["__RequestVerificationToken"] = Antiforgery().Match(page).Groups[1].Value,
        }), Ct);

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex Antiforgery();
}
