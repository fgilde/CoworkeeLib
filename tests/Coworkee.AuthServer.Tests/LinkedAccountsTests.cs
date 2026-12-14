using System.Net;
using System.Text.RegularExpressions;
using Coworkee.AuthServer.Pages.Account.Manage;
using Coworkee.Contracts.Auditing;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Security;
using Coworkee.Identity.Domain;
using Coworkee.Infrastructure.Auditing;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.AuthServer.Tests;

public sealed partial class LinkedAccountsTests(AuthApp app) : IAsyncLifetime
{
    private const string Page = "/Account/Manage/LinkedAccounts";
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(true, 0, false, true)]
    [InlineData(false, 0, false, false)]
    [InlineData(false, 1, false, true)]
    [InlineData(false, 0, true, true)]
    public void The_last_way_in_stays(bool password, int otherOfferedLogins, bool passkey, bool expected) =>
        LinkedAccountsModel.CanRemove(password, otherOfferedLogins, passkey).ShouldBe(expected);

    [Fact]
    public async Task A_user_links_an_offered_provider_and_sees_it()
    {
        var browser = await SignInWithPasswordAsync();
        (await browser.GetStringAsync(Page, Ct)).ShouldContain("data-provider=\"keycloak\"");

        using var challenge = await PostAsync(browser, Page, "Link", new() { ["provider"] = "keycloak" });
        challenge.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        challenge.Headers.Location!.Host.ShouldBe("keycloak.test");
        (await PostAsync(browser, Page, "Link", new() { ["provider"] = "nowhere" })).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        (await browser.GetAsync($"/test/external?sub=kc-link&email=admin@acme.test&xsrf={_setup.AdminUserId}", Ct)).EnsureSuccessStatusCode();
        var page = await browser.GetStringAsync($"{Page}?handler=LinkCallback&provider=keycloak", Ct);

        page.ShouldContain("data-testid=\"linked-account\"");
        page.ShouldContain("Keycloak");
        (await LoginsAsync(_setup.AdminUserId)).ShouldBe([("keycloak", "kc-link")]);
        var events = await app.InDbAsync(db => db.Set<SecurityEvent>().AsNoTracking().Where(e => e.Action == SecurityActions.ExternalLoginLinked).ToListAsync(Ct));
        events.ShouldHaveSingleItem().ShouldSatisfyAllConditions(e => e.UserId.ShouldBe(_setup.AdminUserId), e => e.Details!.ShouldContain("keycloak"));
    }

    [Fact]
    public async Task Only_the_provider_that_was_started_is_linked()
    {
        var browser = await SignInWithPasswordAsync();
        (await browser.GetAsync($"/test/external?sub=kc-x&email=admin@acme.test&xsrf={_setup.AdminUserId}", Ct)).EnsureSuccessStatusCode();

        var page = await browser.GetStringAsync($"{Page}?handler=LinkCallback&provider=trusted", Ct);

        page.ShouldContain("class=\"error\"");
        (await LoginsAsync(_setup.AdminUserId)).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("&xsrf=00000000-0000-0000-0000-000000000001")]
    public async Task A_callback_not_bound_to_the_signed_in_user_links_nothing(string xsrf)
    {
        var browser = await SignInWithPasswordAsync();
        (await browser.GetAsync($"/test/external?sub=kc-bound&email=admin@acme.test{xsrf}", Ct)).EnsureSuccessStatusCode();
        (await browser.GetStringAsync("/test/has-external", Ct)).ShouldBe("true");

        var page = await browser.GetStringAsync($"{Page}?handler=LinkCallback&provider=keycloak", Ct);

        page.ShouldContain("class=\"error\"");
        (await LoginsAsync(_setup.AdminUserId)).ShouldBeEmpty();
        (await app.InDbAsync(db => db.Set<SecurityEvent>().CountAsync(e => e.Action == SecurityActions.ExternalLoginLinked, Ct))).ShouldBe(0);
        (await browser.GetStringAsync("/test/has-external", Ct)).ShouldBe("false");
    }

    [Fact]
    public async Task Linking_an_account_of_another_user_is_refused()
    {
        var other = await CreateUserAsync("eve@acme.test", ("keycloak", "kc-eve", "Keycloak"));
        var browser = await SignInWithPasswordAsync();
        (await browser.GetAsync($"/test/external?sub=kc-eve&email=admin@acme.test&xsrf={_setup.AdminUserId}", Ct)).EnsureSuccessStatusCode();

        var page = await browser.GetStringAsync($"{Page}?handler=LinkCallback&provider=keycloak", Ct);

        page.ShouldContain("This account is already linked to another user.");
        (await LoginsAsync(_setup.AdminUserId)).ShouldBeEmpty();
        (await LoginsAsync(other)).ShouldBe([("keycloak", "kc-eve")]);
    }

    [Fact]
    public async Task Linking_an_account_of_ones_own_again_says_so_and_unlinking_names_it()
    {
        await AddLoginAsync(_setup.AdminUserId, "keycloak", "kc-own", "Keycloak");
        var browser = await SignInWithPasswordAsync();
        (await browser.GetAsync($"/test/external?sub=kc-own&email=admin@acme.test&xsrf={_setup.AdminUserId}", Ct)).EnsureSuccessStatusCode();

        var page = await browser.GetStringAsync($"{Page}?handler=LinkCallback&provider=keycloak", Ct);

        page.ShouldContain("You have linked this account already.");
        page.ShouldNotContain("another user");
        page.ShouldContain("aria-label=\"Unlink Keycloak\"");
        (await LoginsAsync(_setup.AdminUserId)).ShouldBe([("keycloak", "kc-own")]);
    }

    [Fact]
    public async Task The_account_page_links_to_the_linked_accounts_only_with_providers_or_links()
    {
        var browser = await SignInWithPasswordAsync();
        (await browser.GetStringAsync("/Account/Manage", Ct)).ShouldContain("href=\"/Account/Manage/LinkedAccounts\"");

        await app.SetSettingAsync(Coworkee.Contracts.Configuration.AuthSettings.SignInMethods, "password");

        (await browser.GetStringAsync("/Account/Manage", Ct)).ShouldNotContain("LinkedAccounts");
    }

    [Fact]
    public async Task The_last_way_in_cannot_be_unlinked()
    {
        var solo = await CreateUserAsync("solo@acme.test", ("keycloak", "kc-solo", "Keycloak"), password: null);
        var browser = app.Browser();
        (await browser.GetAsync("/test/external?sub=kc-solo&email=solo@acme.test", Ct)).EnsureSuccessStatusCode();
        (await browser.GetAsync("/Account/ExternalLogin?handler=Callback", Ct)).StatusCode.ShouldBe(HttpStatusCode.Redirect);

        using var response = await PostAsync(browser, Page, "Remove", new() { ["provider"] = "keycloak", ["key"] = "kc-solo" });
        var html = await response.Content.ReadAsStringAsync(Ct);

        html.ShouldContain("This is your only way to sign in.");
        (await LoginsAsync(solo)).ShouldBe([("keycloak", "kc-solo")]);
    }

    [Fact]
    public async Task A_provider_no_longer_offered_is_listed_and_removable_when_a_password_exists()
    {
        await AddLoginAsync(_setup.AdminUserId, "retired", "old-1", "Old IdP");
        var browser = await SignInWithPasswordAsync();

        var page = await browser.GetStringAsync(Page, Ct);
        page.ShouldContain("Old IdP");
        page.ShouldContain("no longer offered");
        using var response = await PostAsync(browser, Page, "Remove", new() { ["provider"] = "retired", ["key"] = "old-1" });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await LoginsAsync(_setup.AdminUserId)).ShouldBeEmpty();
        (await app.InDbAsync(db => db.Set<SecurityEvent>().CountAsync(e => e.Action == SecurityActions.ExternalLoginRemoved, Ct))).ShouldBe(1);
    }

    private async Task<HttpClient> SignInWithPasswordAsync()
    {
        var browser = app.Browser();
        var login = await browser.GetStringAsync("/Account/Login", Ct);
        using var response = await browser.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = Token(login), ["Input.Email"] = "admin@acme.test", ["Input.Password"] = "Admin#12345",
        }), Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        return browser;
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient browser, string url, string handler, Dictionary<string, string> fields)
    {
        fields["__RequestVerificationToken"] = Token(await browser.GetStringAsync(url, Ct));
        return await browser.PostAsync($"{url}?handler={handler}", new FormUrlEncodedContent(fields), Ct);
    }

    private static string Token(string html) => Antiforgery().Match(html).Groups[1].Value;

    private Task<Guid> CreateUserAsync(string email, (string Provider, string Key, string Name) login, string? password = "Passw0rd!x") => app.InDbAsync(async db =>
    {
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(null, null));
        using var scope = app.App.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var user = new User { TenantId = _setup.TenantId, UserName = email, Email = email, EmailConfirmed = true };
        (password is null ? await users.CreateAsync(user) : await users.CreateAsync(user, password)).Succeeded.ShouldBeTrue();
        (await users.AddLoginAsync(user, new UserLoginInfo(login.Provider, login.Key, login.Name))).Succeeded.ShouldBeTrue();
        await scope.ServiceProvider.GetRequiredService<AuthTestDbContext>().SaveChangesAsync(Ct);
        return user.Id;
    });

    private async Task AddLoginAsync(Guid userId, string provider, string key, string name) => await app.InDbAsync(async db =>
    {
        db.Set<IdentityUserLogin<Guid>>().Add(new() { UserId = userId, LoginProvider = provider, ProviderKey = key, ProviderDisplayName = name });
        return await db.SaveChangesAsync(Ct);
    });

    private async Task<List<(string Provider, string Key)>> LoginsAsync(Guid userId) => await app.InDbAsync(async db =>
        (await db.Set<IdentityUserLogin<Guid>>().AsNoTracking().Where(l => l.UserId == userId).ToListAsync(Ct)).Select(l => (l.LoginProvider, l.ProviderKey)).ToList());

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex Antiforgery();
}
