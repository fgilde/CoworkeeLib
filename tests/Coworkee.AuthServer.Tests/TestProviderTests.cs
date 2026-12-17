using System.Net;
using System.Text.RegularExpressions;
using Coworkee.Account;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Security;
using Coworkee.Identity.Domain;
using Coworkee.Identity.Sessions;
using Coworkee.Infrastructure.Auditing;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.AuthServer.Tests;

public sealed partial class TestProviderTests(AuthApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync()
    {
        _setup = await app.SetupAsync();
        // the provider is registered but not offered: the test works anyway
        await app.SetSettingAsync(AuthSettings.SignInMethods, "password");
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Only_system_admins_may_test()
    {
        using var anonymous = app.Browser();
        var redirected = await anonymous.GetAsync("/Account/TestProvider?scheme=keycloak", Ct);
        redirected.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        redirected.Headers.Location!.OriginalString.ShouldContain("/Account/Login");

        await CreateUserAsync("eve@acme.test");
        using var normal = await SignInAsync("eve@acme.test", "Passw0rd!x");
        (await normal.GetAsync("/Account/TestProvider?scheme=keycloak", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await normal.GetAsync("/Account/TestProvider?handler=Result&scheme=keycloak", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_test_challenges_the_provider_even_when_it_is_not_offered()
    {
        using var admin = await SignInAsync("admin@acme.test", "Admin#12345");

        var challenge = await admin.GetAsync("/Account/TestProvider?scheme=keycloak", Ct);

        challenge.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        challenge.Headers.Location!.Host.ShouldBe("keycloak.test");
        // the round trip names the provider it was started for under its own item, never the one of a sign-in
        var state = QueryHelpers.ParseQuery(challenge.Headers.Location.Query)["state"].ToString();
        var items = app.App.Services.GetRequiredService<Microsoft.Extensions.Options.IOptionsMonitor<Microsoft.AspNetCore.Authentication.OpenIdConnect.OpenIdConnectOptions>>().Get("keycloak")
            .StateDataFormat.Unprotect(state)!.Items;
        items["coworkee.test-scheme"].ShouldBe("keycloak");
        items.ShouldNotContainKey("LoginProvider");
        (await admin.GetAsync("/Account/TestProvider?scheme=unknown", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_result_shows_what_the_provider_sent_and_keeps_the_admin_signed_in_as_himself()
    {
        using var admin = await SignInAsync("admin@acme.test", "Admin#12345");
        var before = await CountsAsync();
        (await admin.GetAsync("/test/external?sub=kc-9&email=x@acme.test&given=Xaver&test=true", Ct)).EnsureSuccessStatusCode();

        var result = await admin.GetAsync("/Account/TestProvider?handler=Result&scheme=keycloak", Ct);
        var html = await result.Content.ReadAsStringAsync(Ct);

        result.StatusCode.ShouldBe(HttpStatusCode.OK);
        result.Headers.CacheControl!.NoStore.ShouldBeTrue();
        html.ShouldContain("x@acme.test");
        html.ShouldContain("kc-9");
        html.ShouldContain("Xaver");
        html.ShouldContain(">verified<");
        // the admin's own session is untouched, the external cookie is gone, nobody was created or logged
        (await admin.GetStringAsync("/test/whoami", Ct)).ShouldBe("admin@acme.test");
        (await admin.GetStringAsync("/Account/TestProvider?handler=Result&scheme=keycloak", Ct)).ShouldNotContain("x@acme.test");
        (await CountsAsync()).ShouldBe(before);
        (await app.InDbAsync(db => db.Set<IdentityUserLogin<Guid>>().CountAsync(l => l.ProviderKey == "kc-9", Ct))).ShouldBe(0);
        (await app.InDbAsync(db => db.Set<SecurityEvent>().CountAsync(e => e.Details!.Contains("kc-9") || e.Details!.Contains("keycloak"), Ct))).ShouldBe(0);
    }

    [Fact]
    public async Task The_result_of_another_provider_is_not_shown()
    {
        using var admin = await SignInAsync("admin@acme.test", "Admin#12345");
        (await admin.GetAsync("/test/external?sub=kc-10&email=x@acme.test&test=true", Ct)).EnsureSuccessStatusCode();

        var html = await admin.GetStringAsync("/Account/TestProvider?handler=Result&scheme=trusted", Ct);

        html.ShouldContain("did not confirm the sign-in");
        html.ShouldNotContain("x@acme.test");
        (await admin.GetStringAsync("/test/has-external", Ct)).ShouldBe("false");
    }

    [Fact]
    public async Task A_test_answer_never_signs_in_and_a_sign_in_answer_is_no_test_result()
    {
        await app.SetSettingAsync(AuthSettings.SignInMethods, "");
        using var browser = app.Browser();
        (await browser.GetAsync("/test/external?sub=kc-11&email=admin@acme.test&test=true", Ct)).EnsureSuccessStatusCode();

        // the external callback does not take the cookie of a test as a sign-in, not even for an existing user's address
        (await browser.GetStringAsync("/Account/ExternalLogin?handler=Callback&returnUrl=%2Fhome", Ct)).ShouldContain("did not confirm the sign-in");
        (await browser.GetStringAsync("/test/whoami", Ct)).ShouldBe("nobody");
        (await app.InDbAsync(db => db.Set<IdentityUserLogin<Guid>>().CountAsync(l => l.ProviderKey == "kc-11", Ct))).ShouldBe(0);

        using var admin = await SignInAsync("admin@acme.test", "Admin#12345");
        (await admin.GetAsync("/test/external?sub=kc-12&email=x@acme.test", Ct)).EnsureSuccessStatusCode();
        (await admin.GetStringAsync("/Account/TestProvider?handler=Result&scheme=keycloak", Ct)).ShouldContain("did not confirm the sign-in");
    }

    [Fact]
    public async Task A_long_provider_error_is_cut()
    {
        using var admin = await SignInAsync("admin@acme.test", "Admin#12345");

        var html = await admin.GetStringAsync("/Account/TestProvider?handler=Result&scheme=keycloak&remoteError=" + new string('e', 300), Ct);

        html.ShouldContain(new string('e', 200));
        html.ShouldNotContain(new string('e', 201));
    }

    [Fact]
    public async Task A_provider_error_is_shown()
    {
        using var admin = await SignInAsync("admin@acme.test", "Admin#12345");

        var html = await admin.GetStringAsync("/Account/TestProvider?handler=Result&scheme=keycloak&remoteError=" + Uri.EscapeDataString("access_denied <b>"), Ct);

        html.ShouldContain("access_denied &lt;b&gt;");
    }

    // users, sessions and security-log entries: a test sign-in changes none of them
    private Task<(int Users, int Sessions, int Events)> CountsAsync() => app.InDbAsync(async db => (
        await db.Set<User>().IgnoreQueryFilters().CountAsync(Ct), await db.Set<UserSession>().IgnoreQueryFilters().CountAsync(Ct), await db.Set<SecurityEvent>().CountAsync(Ct)));

    private async Task<HttpClient> SignInAsync(string email, string password)
    {
        var browser = app.Browser();
        var page = await browser.GetStringAsync("/Account/Login", Ct);
        var response = await browser.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = Antiforgery().Match(page).Groups[1].Value,
            ["Input.Email"] = email,
            ["Input.Password"] = password,
        }), Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        return browser;
    }

    private async Task CreateUserAsync(string email)
    {
        await using var scope = app.App.Services.CreateAsyncScope();
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(null, null));
        var users = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<User>>();
        (await users.CreateAsync(new User { TenantId = _setup.TenantId, UserName = email, Email = email, EmailConfirmed = true }, "Passw0rd!x")).Succeeded.ShouldBeTrue();
        await scope.ServiceProvider.GetRequiredService<AuthTestDbContext>().SaveChangesAsync(Ct);
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex Antiforgery();
}
