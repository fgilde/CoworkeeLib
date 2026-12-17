using System.Net;
using System.Text.RegularExpressions;
using Coworkee.Contracts.Identity;
using Coworkee.Identity.Domain;
using Coworkee.Identity.Users;
using Coworkee.Identity.Users.Fields;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.AuthServer.Tests;

/// <summary>A required consent the user has not accepted in its current version stops the sign-in until he accepts; nothing else is stopped.</summary>
public sealed class ConsentGateTests(AuthApp app) : IAsyncLifetime
{
    private const string Password = "Passw0rd!x";
    private SetupResultDto _setup = null!;

    private UserFieldOptions Code => app.App.Services.GetRequiredService<IOptionsMonitor<UserFieldOptions>>().CurrentValue;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public async ValueTask DisposeAsync()
    {
        Code.Fields.Clear();
        await app.App.Services.GetRequiredService<HybridCache>().RemoveByTagAsync(UserFieldCatalog.CacheTag, Ct);
    }

    [Fact]
    public async Task A_raised_version_stops_the_sign_in_until_accepted()
    {
        var bob = await CreateUserAsync("bob@acme.test", """{"terms":{"accepted":true,"at":"2026-01-01T00:00:00Z","version":1}}""");
        new UserFieldsBuilder(Code).Consent("terms", "I agree to the [terms].", link: "/terms", version: 2).Required();
        var flow = new OidcFlow(app);
        (await flow.LoginAsync("bob@acme.test", Password, flow.AuthorizeUrl)).StatusCode.ShouldBe(HttpStatusCode.Redirect);

        var gate = await flow.FollowAsync(await flow.AuthorizeAsync());
        gate.StatusCode.ShouldBe(HttpStatusCode.OK);
        var page = gate.RequestMessage!.RequestUri!.PathAndQuery;
        page.ShouldStartWith("/Account/AcceptConsents?returnUrl=%2Fconnect%2Fauthorize");
        gate.Headers.CacheControl!.NoStore.ShouldBeTrue();
        var html = await gate.Content.ReadAsStringAsync(Ct);
        html.ShouldContain("id=\"consent-terms\"");
        html.ShouldContain("I agree to the <a href=\"/terms\" target=\"_blank\" rel=\"noopener\">terms</a>.");

        var unticked = await flow.PostFormAsync(page, []);
        unticked.Response.StatusCode.ShouldBe(HttpStatusCode.OK);
        WebUtility.HtmlDecode(unticked.Html).ShouldContain("Accept \"I agree to the terms.\" to continue.");

        var ticked = await flow.PostFormAsync(page, new() { ["Accepted"] = "terms" });
        ticked.Response.Headers.Location!.OriginalString.ShouldStartWith("/connect/authorize");
        await flow.RedeemAsync(await flow.FollowAsync(ticked.Response));
        var terms = UserFieldValues.Consent(UserFieldValues.Parse(await PropertiesAsync(bob))["terms"])!;
        (terms.Accepted, terms.Version).ShouldBe((true, 2));
    }

    [Fact]
    public async Task A_consent_the_profile_does_not_offer_is_still_accepted_on_the_gate()
    {
        var bob = await CreateUserAsync("bob@acme.test");
        new UserFieldsBuilder(Code)
            .Consent("terms", "I agree to the terms.").Required().Profile(UserFieldProfile.ReadOnly)
            .Consent("privacy", "I read the privacy notice.").Required().Profile(UserFieldProfile.Hidden);
        var flow = new OidcFlow(app);
        await flow.LoginAsync("bob@acme.test", Password, flow.AuthorizeUrl);
        var page = (await flow.FollowAsync(await flow.AuthorizeAsync())).RequestMessage!.RequestUri!.PathAndQuery;
        page.ShouldStartWith("/Account/AcceptConsents");

        var ticked = await flow.PostFormAsync(page, new() { ["Accepted[0]"] = "terms", ["Accepted[1]"] = "privacy" });

        ticked.Response.StatusCode.ShouldBe(HttpStatusCode.Redirect, ticked.Html);
        await flow.RedeemAsync(await flow.FollowAsync(ticked.Response));
        var stored = UserFieldValues.Parse(await PropertiesAsync(bob));
        UserFieldValues.Consent(stored["terms"])!.Accepted.ShouldBeTrue();
        UserFieldValues.Consent(stored["privacy"])!.Accepted.ShouldBeTrue();
    }

    [Fact]
    public async Task Impersonation_and_refresh_pass_the_gate()
    {
        var bob = await CreateUserAsync("bob@acme.test");
        var admin = new OidcFlow(app);
        await admin.SignInAsync("admin@acme.test", "Admin#12345");
        var own = new OidcFlow(app);
        var tokens = await own.SignInAsync("bob@acme.test", Password);
        new UserFieldsBuilder(Code).Consent("terms", "I agree to the terms.").Required();

        (await own.RefreshAsync(tokens)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var ticket = (await OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId, new StartImpersonation(bob))).Value.Ticket;
        var redeemed = await admin.Browser.GetAsync($"/Account/Impersonate?ticket={Uri.EscapeDataString(ticket)}&returnUrl={Uri.EscapeDataString(admin.AuthorizeUrl)}", Ct);
        await admin.RedeemAsync(await admin.FollowAsync(redeemed));
    }

    [Fact]
    public async Task A_consent_no_longer_required_releases_at_once()
    {
        await CreateUserAsync("bob@acme.test");
        await app.InDbAsync(db =>
        {
            db.Add(new UserField { Key = "terms", Source = UserFieldSource.Ui, Type = UserFieldType.Consent, Label = "I agree to the terms.", Required = true,
                Registration = UserFieldRegistration.Required, Version = 1 });
            return db.SaveChangesAsync(Ct);
        });
        await DropCacheAsync();
        var flow = new OidcFlow(app);
        await flow.LoginAsync("bob@acme.test", Password, flow.AuthorizeUrl);
        var page = (await flow.FollowAsync(await flow.AuthorizeAsync())).RequestMessage!.RequestUri!.PathAndQuery;
        page.ShouldStartWith("/Account/AcceptConsents");

        await app.InDbAsync(async db =>
        {
            var field = await db.Set<UserField>().SingleAsync(f => f.Key == "terms", Ct);
            (field.Required, field.Registration) = (false, UserFieldRegistration.Optional);
            return await db.SaveChangesAsync(Ct);
        });
        await DropCacheAsync();

        using var released = await flow.Browser.GetAsync(page, Ct);
        released.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        released.Headers.Location!.OriginalString.ShouldStartWith("/connect/authorize");
        await flow.RedeemAsync(await flow.FollowAsync(released));
    }

    [Fact]
    public async Task Declining_offers_sign_out()
    {
        await CreateUserAsync("bob@acme.test");
        new UserFieldsBuilder(Code).Consent("terms", "I agree to the terms.").Required();
        var flow = new OidcFlow(app);
        await flow.LoginAsync("bob@acme.test", Password, flow.AuthorizeUrl);
        var html = await (await flow.FollowAsync(await flow.AuthorizeAsync())).Content.ReadAsStringAsync(Ct);

        // the actions row keeps the gap of the sign-out button to the accept button above
        html.ShouldContain("<form method=\"post\" class=\"actions\" action=\"/Account/Logout\">");
        var token = Regex.Match(html[html.IndexOf("action=\"/Account/Logout\"", StringComparison.Ordinal)..], "name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"").Groups[1].Value;
        (await flow.Browser.PostAsync("/Account/Logout", new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = token }), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        (await flow.Browser.GetStringAsync("/test/whoami", Ct)).ShouldBe("nobody");
    }

    [Fact]
    public async Task The_gate_never_redirects_off_site()
    {
        await CreateUserAsync("bob@acme.test");
        new UserFieldsBuilder(Code).Consent("terms", "I agree to the terms.").Required();
        var flow = new OidcFlow(app);
        await flow.LoginAsync("bob@acme.test", Password);

        var accepted = await flow.PostFormAsync("/Account/AcceptConsents?returnUrl=" + Uri.EscapeDataString("https://evil.test/"), new() { ["Accepted"] = "terms" });

        accepted.Response.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        accepted.Response.Headers.Location!.OriginalString.ShouldBe("/");
    }

    [Fact]
    public async Task A_consent_asked_only_on_registration_lets_existing_users_in_also_after_a_new_version()
    {
        await CreateUserAsync("bob@acme.test");
        await CreateUserAsync("eve@acme.test", """{"terms":{"accepted":true,"at":"2026-01-01T00:00:00Z","version":1}}""");
        new UserFieldsBuilder(Code).Consent("terms", "I agree to the [terms].", link: "/terms", version: 2).Required().OnRegistration().AskExistingUsers(false);

        (await new OidcFlow(app).SignInAsync("bob@acme.test", Password)).GetProperty("access_token").GetString().ShouldNotBeNullOrEmpty();
        (await new OidcFlow(app).SignInAsync("eve@acme.test", Password)).GetProperty("access_token").GetString().ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task A_consent_of_the_admin_page_asked_only_on_registration_does_not_gate()
    {
        await CreateUserAsync("bob@acme.test");
        await app.InDbAsync(db =>
        {
            db.Add(new UserField { Key = "terms", Source = UserFieldSource.Ui, Type = UserFieldType.Consent, Label = "I agree to the terms.", Required = true,
                Registration = UserFieldRegistration.Required, Version = 1, AskExistingUsers = false });
            return db.SaveChangesAsync(Ct);
        });
        await DropCacheAsync();

        (await new OidcFlow(app).SignInAsync("bob@acme.test", Password)).GetProperty("access_token").GetString().ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task Optional_consents_never_gate()
    {
        await CreateUserAsync("bob@acme.test");
        new UserFieldsBuilder(Code).Consent("news", "I want the newsletter.").OnRegistration();

        var tokens = await new OidcFlow(app).SignInAsync("bob@acme.test", Password);

        tokens.GetProperty("access_token").GetString().ShouldNotBeNullOrEmpty();
    }

    private Task DropCacheAsync() => app.App.Services.GetRequiredService<HybridCache>().RemoveByTagAsync(UserFieldCatalog.CacheTag, Ct).AsTask();

    private async Task<Guid> CreateUserAsync(string email, string? properties = null)
    {
        var id = (await OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId, new CreateUser(new CreateUserRequest(email, Password, null, null)))).Value.Id;
        if (properties is not null)
        {
            await app.InDbAsync(db => db.Set<User>().Where(u => u.Id == id).ExecuteUpdateAsync(u => u.SetProperty(x => x.Properties, properties), Ct));
        }

        return id;
    }

    private Task<string?> PropertiesAsync(Guid userId) => app.InDbAsync(db => db.Set<User>().Where(u => u.Id == userId).Select(u => u.Properties).SingleAsync(Ct));
}
