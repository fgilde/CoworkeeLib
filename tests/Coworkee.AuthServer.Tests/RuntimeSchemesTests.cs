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
    public async Task A_provider_switched_off_and_on_again_with_changed_options_uses_the_new_ones()
    {
        Providers["acme"] = new() { Authority = "http://old.test/realms/demo", ClientId = "id", RequireHttpsMetadata = false };
        try
        {
            await ForgetAsync();
            using var browser = app.Browser();
            using (var first = await PostExternalAsync(browser, await browser.GetStringAsync("/Account/Login", Ct), "acme"))
            {
                first.Headers.Location!.Host.ShouldBe("old.test");
            }

            Providers["acme"].Enabled = false;
            await ForgetAsync();
            (await browser.GetStringAsync("/Account/Login", Ct)).ShouldNotContain("data-provider=\"acme\"");
            // something reads the scheme's options while it is away
            app.App.Services.GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>().Get("acme").Authority.ShouldBeNull();

            Providers["acme"] = new() { Authority = "http://new.test/realms/demo", ClientId = "id", RequireHttpsMetadata = false };
            await ForgetAsync();

            using var second = await PostExternalAsync(browser, await browser.GetStringAsync("/Account/Login", Ct), "acme");
            second.Headers.Location!.Host.ShouldBe("new.test");
        }
        finally
        {
            Providers.Remove("acme");
            await ForgetAsync();
        }
    }

    [Fact]
    public async Task A_reload_with_a_bad_provider_keeps_the_last_good_configuration()
    {
        const string Bad = "Coworkee:Auth:External:Providers:password:";
        var configuration = (Microsoft.Extensions.Configuration.IConfigurationRoot)app.App.Services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>();
        (await app.Browser().GetAsync("/Account/Login", Ct)).EnsureSuccessStatusCode();
        configuration[Bad + "Authority"] = "http://bad.test/realms/demo";
        configuration[Bad + "ClientId"] = "id";
        configuration[Bad + "RequireHttpsMetadata"] = "false";
        configuration[Bad + "Enabled"] = "true";
        // the options monitor reads the changed options at once and throws, as with a changed file; the reload itself goes through
        Should.Throw<AggregateException>(configuration.Reload);
        try
        {
            await ForgetAsync();
            Should.Throw<OptionsValidationException>(() => app.App.Services.GetRequiredService<IOptionsMonitor<AuthServerOptions>>().CurrentValue);

            using var first = await app.Browser().GetAsync("/Account/Login", Ct);
            using var second = await app.Browser().GetAsync("/Account/Login", Ct);

            (first.StatusCode, second.StatusCode).ShouldBe((HttpStatusCode.OK, HttpStatusCode.OK));
            var page = await second.Content.ReadAsStringAsync(Ct);
            page.ShouldContain("data-provider=\"keycloak\"");
            page.ShouldNotContain("data-provider=\"password\"");
            app.Warnings.Messages.Count(m => m.Contains("last valid one stays", StringComparison.Ordinal)).ShouldBe(1);
        }
        finally
        {
            configuration[Bad + "Enabled"] = "false";
            configuration.Reload();
            await ForgetAsync();
        }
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

        var result = new ExternalProviderValidation(handlers: [new ExternalSchemeHandler(ExternalProviderType.OpenIdConnect, typeof(OpenIdConnectHandler))])
            .Validate(null, options);

        result.Failed.ShouldBeTrue();
        result.FailureMessage!.ShouldContain("Coworkee.Auth.OAuth");
    }

    [Fact]
    public void Startup_fails_clearly_for_a_scheme_that_is_no_sign_in_method_key()
    {
        var handlers = new[] { ExternalProviderType.OpenIdConnect, ExternalProviderType.Keycloak }
            .Select(type => new ExternalSchemeHandler(type, typeof(OpenIdConnectHandler))).ToList();
        var options = new AuthServerOptions();
        // the schemes apps had before the sign-in methods keep starting
        options.External.AddOpenIdConnect("Company", "https://id.test", "id", null);
        options.External.AddOpenIdConnect("AzureAD", "https://id.test", "id", null);
        options.External.AddOpenIdConnect("my_idp", "https://id.test", "id", null);
        options.External.AddOpenIdConnect("corp.sso", "https://id.test", "id", null);
        options.External.AddOpenIdConnect("x", "https://id.test", "id", null);
        options.External.AddOpenIdConnect("1st sso", "https://id.test", "id", null);
        options.External.AddOpenIdConnect("Password", "https://id.test", "id", null);
        options.External.AddOpenIdConnect("a,b", "https://id.test", "id", null);
        options.External.AddOpenIdConnect(" padded ", "https://id.test", "id", null);
        options.External.AddOpenIdConnect("", "https://id.test", "id", null);
        options.External.AddOpenIdConnect("Off", "https://id.test", "id", null, p => p.Enabled = false);

        var result = new ExternalProviderValidation(handlers).Validate(null, options);

        result.Failures!.Count().ShouldBe(4);
        result.FailureMessage!.ShouldContain("'Password'");
        result.FailureMessage!.ShouldContain("'a,b'");
        result.FailureMessage!.ShouldContain("' padded '");
        result.FailureMessage!.ShouldContain("''");
        new ExternalProviderValidation(handlers).Validate(null, new AuthServerOptions { External = new ExternalLoginOptions().AddKeycloak("keycloak", "https://id.test", "id", null) })
            .Succeeded.ShouldBeTrue();
    }

    [Fact]
    public void Startup_fails_clearly_for_schemes_that_differ_only_in_case()
    {
        var handlers = new[] { new ExternalSchemeHandler(ExternalProviderType.OpenIdConnect, typeof(OpenIdConnectHandler)) };
        var options = new AuthServerOptions();
        options.External.Providers = new(StringComparer.Ordinal);
        options.External.AddOpenIdConnect("Company", "https://id.test", "id", null);
        options.External.AddOpenIdConnect("company", "https://id.test", "id", null);
        options.External.AddOpenIdConnect("Other", "https://id.test", "id", null);
        options.External.AddOpenIdConnect("other", "https://id.test", "id", null, p => p.Enabled = false);

        var result = new ExternalProviderValidation(handlers).Validate(null, options);

        result.Failures!.ShouldHaveSingleItem().ShouldBe("Sign-in providers 'Company', 'company' have the same scheme apart from the case: rename all but one.");
    }

    [Theory]
    [InlineData("Company")]
    [InlineData("AzureAD")]
    [InlineData("my_idp")]
    public async Task A_configured_scheme_in_any_case_signs_in_is_selected_and_linked(string scheme)
    {
        Providers[scheme] = new() { DisplayName = "Company SSO", Authority = "http://company.test/realms/demo", ClientId = "id", RequireHttpsMetadata = false };
        try
        {
            await SyncAsync();
            using var browser = app.Browser();
            var page = await browser.GetStringAsync("/Account/Login", Ct);
            page.ShouldContain($"data-provider=\"{scheme}\"");
            using (var challenge = await PostExternalAsync(browser, page, scheme.ToUpperInvariant()))
            {
                challenge.Headers.Location!.Host.ShouldBe("company.test");
            }

            // the admin page stores the selection in lower case
            var selection = SignInMethodKeys.Format(true, [scheme], ["keycloak", "trusted", scheme]);
            selection.ShouldBe($"password,{scheme.ToLowerInvariant()}");
            await using (var scope = app.App.Services.CreateAsyncScope())
            {
                (await scope.ServiceProvider.GetServices<Coworkee.Settings.ISettingWriteCheck>().Single(c => c.Name == AuthSettings.SignInMethods).CheckAsync(selection, Ct))
                    .ShouldBeNull();
            }

            await app.SetSettingAsync(AuthSettings.SignInMethods, selection);
            page = await browser.GetStringAsync("/Account/Login", Ct);
            page.ShouldContain($"data-provider=\"{scheme}\"");
            page.ShouldNotContain("data-provider=\"keycloak\"");

            (await browser.GetAsync($"/test/external?sub=co-1&email=admin@acme.test&provider={scheme}", Ct)).EnsureSuccessStatusCode();
            using (var callback = await browser.GetAsync("/Account/ExternalLogin?handler=Callback&returnUrl=%2Fhome", Ct))
            {
                callback.Headers.Location!.OriginalString.ShouldBe("/home");
            }

            (await browser.GetStringAsync("/test/whoami", Ct)).ShouldBe("admin@acme.test");
            var linked = await browser.GetStringAsync("/Account/Manage/LinkedAccounts", Ct);
            linked.ShouldContain("Company SSO");
            linked.ShouldNotContain("no longer offered");
            using (var link = await browser.PostAsync("/Account/Manage/LinkedAccounts?handler=Link", new FormUrlEncodedContent(new Dictionary<string, string>
                   {
                       ["provider"] = scheme.ToLowerInvariant(), ["__RequestVerificationToken"] = Antiforgery().Match(linked).Groups[1].Value,
                   }), Ct))
            {
                link.Headers.Location!.Host.ShouldBe("company.test");
            }
        }
        finally
        {
            Providers.Remove(scheme);
            await SyncAsync();
        }
    }

    [Fact]
    public void The_cache_entry_stays_out_of_the_distributed_cache() =>
        ExternalSchemes.Entry.Flags!.Value.HasFlag(HybridCacheEntryFlags.DisableDistributedCache).ShouldBeTrue();

    // what a change of the options does: the table gets the providers of the configuration, the merged list is read anew
    private async Task SyncAsync()
    {
        await app.App.Services.GetRequiredService<SignInProviderSync>().SyncAsync(Ct);
        await ForgetAsync();
    }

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
