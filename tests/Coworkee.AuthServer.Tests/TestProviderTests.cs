using System.Net;
using System.Text.RegularExpressions;
using Coworkee.Account;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Security;
using Coworkee.Identity.Domain;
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
        (await admin.GetAsync("/Account/TestProvider?scheme=unknown", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_result_shows_what_the_provider_sent_and_keeps_the_admin_signed_in_as_himself()
    {
        using var admin = await SignInAsync("admin@acme.test", "Admin#12345");
        (await admin.GetAsync("/test/external?sub=kc-9&email=x@acme.test&given=Xaver", Ct)).EnsureSuccessStatusCode();

        var result = await admin.GetAsync("/Account/TestProvider?handler=Result&scheme=keycloak", Ct);
        var html = await result.Content.ReadAsStringAsync(Ct);

        result.StatusCode.ShouldBe(HttpStatusCode.OK);
        result.Headers.CacheControl!.NoStore.ShouldBeTrue();
        html.ShouldContain("x@acme.test");
        html.ShouldContain("kc-9");
        html.ShouldContain("Xaver");
        html.ShouldContain(">verified<");
        // the admin's own session is untouched, the external cookie is gone, nobody was created or logged
        (await admin.GetAsync("/Account/Manage/ChangePassword", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await admin.GetStringAsync("/Account/TestProvider?handler=Result&scheme=keycloak", Ct)).ShouldNotContain("x@acme.test");
        (await app.InDbAsync(async db => await Task.FromResult(db.Set<User>().Count(u => u.Email == "x@acme.test")))).ShouldBe(0);
    }

    [Fact]
    public async Task A_provider_error_is_shown()
    {
        using var admin = await SignInAsync("admin@acme.test", "Admin#12345");

        var html = await admin.GetStringAsync("/Account/TestProvider?handler=Result&scheme=keycloak&remoteError=" + Uri.EscapeDataString("access_denied <b>"), Ct);

        html.ShouldContain("access_denied &lt;b&gt;");
    }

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
