using System.Net;
using Coworkee.Account;
using Coworkee.AuthServer.Clients;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Theming;
using Coworkee.Identity.Users;
using Coworkee.Identity.Users.Fields;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.AuthServer.Tests;

/// <summary>The account pages behind a sign-in, a client or a provider render through a registered template too (AuthApp: TestFrame).</summary>
public sealed partial class AccountPagesTests
{
    private AuthServerOptions AuthOptions => app.App.Services.GetRequiredService<IOptionsMonitor<AuthServerOptions>>().CurrentValue;

    [Fact]
    public async Task Two_factor_renders_through_the_template()
    {
        var browser = app.Browser();
        (await LoginAsync(browser, "admin@acme.test", Password)).StatusCode.ShouldBe(HttpStatusCode.Redirect);
        var key = SharedKey().Match(await browser.GetStringAsync("/Account/Manage/TwoFactor", Ct)).Groups[1].Value.Replace(" ", string.Empty, StringComparison.Ordinal);
        await PostFormAsync(browser, "/Account/Manage/TwoFactor", new() { ["Code"] = Totp(key) }, "Enable");

        await InTemplateAsync(async () =>
        {
            var fresh = app.Browser();
            var login = await LoginAsync(fresh, "admin@acme.test", Password, "/connect/authorize?x=1");
            login.Headers.Location!.ToString().ShouldContain("/Account/LoginWith2fa");
            return await fresh.GetStringAsync(login.Headers.Location.ToString(), Ct);
        }, "Input.Code");
    }

    [Fact]
    public async Task A_forced_password_change_renders_through_the_template()
    {
        await OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId, new CreateUser(new CreateUserRequest("bob@acme.test", Password, null, null, true)));

        await InTemplateAsync(async () =>
        {
            var flow = new OidcFlow(app);
            await flow.LoginAsync("bob@acme.test", Password, flow.AuthorizeUrl);
            var page = await flow.FollowAsync(await flow.AuthorizeAsync());
            page.RequestMessage!.RequestUri!.PathAndQuery.ShouldStartWith("/Account/ChangePasswordRequired");
            return await page.Content.ReadAsStringAsync(Ct);
        }, "An administrator asks you");
    }

    [Fact]
    public async Task The_consent_of_a_client_renders_through_the_template()
    {
        const string callback = "https://other.test/cb";
        await OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId, new CreateClient(new ClientRequest("partner", "Partner", "public", "explicit", [callback], [],
            [ClientGrantTypes.AuthorizationCode, ClientGrantTypes.RefreshToken], ["openid", "profile", "offline_access"])));

        await InTemplateAsync(async () =>
        {
            var flow = new OidcFlow(app, "partner", callback) { Scope = "openid profile offline_access" };
            await flow.LoginAsync("admin@acme.test", Password, flow.AuthorizeUrl);
            var page = await flow.FollowAsync(await flow.AuthorizeAsync());
            page.RequestMessage!.RequestUri!.PathAndQuery.ShouldStartWith("/Account/Consent");
            return await page.Content.ReadAsStringAsync(Ct);
        }, "asks for access");
    }

    [Fact]
    public async Task Required_consents_render_through_the_template()
    {
        var fields = app.App.Services.GetRequiredService<IOptionsMonitor<UserFieldOptions>>().CurrentValue;
        await OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId, new CreateUser(new CreateUserRequest("eve@acme.test", Password, null, null)));
        new UserFieldsBuilder(fields).Consent("terms", "I agree to the [terms].", link: "/terms").Required();
        try
        {
            await InTemplateAsync(async () =>
            {
                var flow = new OidcFlow(app);
                await flow.LoginAsync("eve@acme.test", Password, flow.AuthorizeUrl);
                var page = await flow.FollowAsync(await flow.AuthorizeAsync());
                page.RequestMessage!.RequestUri!.PathAndQuery.ShouldStartWith("/Account/AcceptConsents");
                return await page.Content.ReadAsStringAsync(Ct);
            }, "id=\"consent-terms\"");
        }
        finally
        {
            fields.Fields.Clear();
            await app.App.Services.GetRequiredService<HybridCache>().RemoveByTagAsync(UserFieldCatalog.CacheTag, Ct);
        }
    }

    [Fact]
    public async Task The_completion_after_a_provider_renders_through_the_template()
    {
        await app.SetSettingAsync(AccountSettings.AllowRegistration, "true");

        await InTemplateAsync(async () =>
        {
            var browser = app.Browser();
            (await browser.GetAsync("/test/external?sub=kc-tf&email=tia@acme.test&given=Tia&family=Frame", Ct)).EnsureSuccessStatusCode();
            using var callback = await browser.GetAsync("/Account/ExternalLogin?handler=Callback&returnUrl=%2Fhome", Ct);
            callback.StatusCode.ShouldBe(HttpStatusCode.Redirect);
            return await browser.GetStringAsync(callback.Headers.Location!.OriginalString, Ct);
        }, "Input.");
    }

    // the page in the frame of the test template, with what makes it that page
    private async Task InTemplateAsync(Func<Task<string>> open, string content)
    {
        AuthOptions.Design = new SignInDesign { Layout = "TestFrame" };
        try
        {
            var html = await open();

            html.ShouldContain("class=\"layout-testframe");
            var frame = html[html.IndexOf("data-testid=\"test-frame\"", StringComparison.Ordinal)..];
            frame.ShouldContain(content);
        }
        finally
        {
            AuthOptions.Design = new SignInDesign();
        }
    }
}
