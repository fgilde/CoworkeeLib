using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Settings;
using Coworkee.Contracts.Widgets;
using Coworkee.Testing;
using Microsoft.AspNetCore.TestHost;

namespace Coworkee.Widgets.Server.Tests;

/// <summary>The popup sign-in: which sites may sign in, the consent per user and site, the login page.</summary>
public sealed class WidgetLoginTests(WidgetsApp fixture) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await fixture.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => fixture.As(_setup.AdminUserId, _setup.TenantId);

    private static async Task SetAsync(HttpClient admin, string name, string value) =>
        (await admin.PutAsJsonAsync("/api/v1/settings/global", new SetSettingsRequest(new Dictionary<string, string?> { [name] = value }), Ct)).EnsureSuccessStatusCode();

    private static async Task<bool> AllowedAsync(HttpClient client, string? origin, string? key = null) =>
        (await client.GetFromJsonAsync<WidgetOriginCheckDto>(
            $"/api/v1/widgets/origins/check?origin={Uri.EscapeDataString(origin ?? "")}&key={Uri.EscapeDataString(key ?? "")}", Ct))!.Allowed;

    private static async Task<bool> ConsentAsync(HttpClient client, string origin) =>
        await client.GetFromJsonAsync<bool>($"/api/v1/widgets/consents?origin={Uri.EscapeDataString(origin)}", Ct);

    [Fact]
    public async Task The_origin_check_says_yes_only_for_listed_or_key_origins()
    {
        var anonymous = fixture.Anonymous();
        (await AllowedAsync(anonymous, "https://unlisted.example")).ShouldBeFalse();
        (await AllowedAsync(anonymous, null)).ShouldBeFalse();
        (await AllowedAsync(anonymous, "null")).ShouldBeFalse();

        await SetAsync(Admin, WidgetSettingNames.Origins, "https://site.example");
        (await AllowedAsync(anonymous, "https://site.example")).ShouldBeTrue();

        const string shop = "https://shop.example";
        var scope = (await Admin.GetFromJsonAsync<PermissionGroupDto[]>("/api/v1/identity/api-keys/scopes?kind=Publishable", Ct))!.SelectMany(g => g.Permissions).First().Name;
        var created = await Admin.PostAsJsonAsync("/api/v1/identity/api-keys",
            new CreateApiKeyRequest("Shop", null, DateTimeOffset.UtcNow.AddDays(30), [scope], ApiKeyKind.Publishable, [shop]), Ct);
        created.EnsureSuccessStatusCode();
        var key = (await created.Content.ReadFromJsonAsync<CreatedApiKeyDto>(Ct))!.Secret;
        (await AllowedAsync(anonymous, shop, key)).ShouldBeTrue();

        await using var app = await fixture.StartAsync(new Dictionary<string, string?> { ["Coworkee:Widgets:PublicUrl"] = "https://api.example", ["Coworkee:Widgets:AppName"] = "Acme" });
        var check = (await app.GetTestClient().GetFromJsonAsync<WidgetOriginCheckDto>("/api/v1/widgets/origins/check?origin=https://api.example", Ct))!;
        check.ShouldBe(new WidgetOriginCheckDto(true, "Acme"));
        await SetAsync(app.GetTestClient().AsUser(_setup.AdminUserId, _setup.TenantId), WidgetSettingNames.OnlyListedOrigins, "true");
        (await AllowedAsync(app.GetTestClient(), "https://api.example")).ShouldBeTrue();
        (await AllowedAsync(app.GetTestClient(), "https://unlisted.example")).ShouldBeFalse();
    }

    [Fact]
    public async Task Consent_is_per_user_and_origin_and_needs_a_sign_in()
    {
        const string a = "https://a.example";
        (await fixture.Anonymous().GetAsync($"/api/v1/widgets/consents?origin={a}", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await fixture.Anonymous().PutAsync($"/api/v1/widgets/consents?origin={a}", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        var user1 = await WidgetsApp.UserAsync(Admin);
        var user2 = await WidgetsApp.UserAsync(Admin);
        var one = fixture.As(user1, _setup.TenantId);
        (await ConsentAsync(one, a)).ShouldBeFalse();

        (await one.PutAsync($"/api/v1/widgets/consents?origin={Uri.EscapeDataString("HTTPS://A.example/page")}", null, Ct)).EnsureSuccessStatusCode();

        (await ConsentAsync(one, a)).ShouldBeTrue();
        (await ConsentAsync(fixture.As(user2, _setup.TenantId), a)).ShouldBeFalse();
        (await ConsentAsync(fixture.As(Guid.NewGuid(), Guid.NewGuid()), a)).ShouldBeFalse();
        (await ConsentAsync(fixture.As(user1, Guid.NewGuid()), a)).ShouldBeFalse();
        (await ConsentAsync(one, "https://b.example")).ShouldBeFalse();
        (await one.GetAsync("/api/v1/widgets/consents?origin=null", Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task An_admins_global_value_is_no_consent()
    {
        const string a = "https://a.example";
        var key = "widgets.consent." + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(a)))[..32];
        (await Admin.PutAsJsonAsync("/api/v1/client-values", new SetClientValueRequest(key, "true", ClientValueScope.Global), Ct)).EnsureSuccessStatusCode();
        var user2 = fixture.As(await WidgetsApp.UserAsync(Admin), _setup.TenantId);
        (await user2.GetFromJsonAsync<ClientValueDto>($"/api/v1/client-values/value?key={key}", Ct))!.Value.ShouldBe("true"); // the key is the consent's

        (await ConsentAsync(user2, a)).ShouldBeFalse();

        (await user2.PutAsync($"/api/v1/widgets/consents?origin={a}", null, Ct)).EnsureSuccessStatusCode();
        (await user2.GetFromJsonAsync<ClientValueDto>($"/api/v1/client-values/value?key={key}", Ct))!.IsUserValue.ShouldBeTrue();
    }

    [Fact]
    public async Task The_login_page_names_the_client_and_redirect()
    {
        var page = await fixture.Anonymous().GetStringAsync("/widgets/login?origin=https://a.example&silent=0", Ct);
        page.ShouldContain("\"clientId\":\"widgets\"");
        page.ShouldContain("\"redirectUri\":\"http://localhost/widgets/login\"");

        await using var app = await fixture.StartAsync(new Dictionary<string, string?> { ["Coworkee:Widgets:PublicUrl"] = "https://api.example/" });
        var response = await app.GetTestClient().GetAsync("/widgets/login", Ct);
        var body = await response.Content.ReadAsStringAsync(Ct);
        body.ShouldContain("\"redirectUri\":\"https://api.example/widgets/login\"");
        // a popup is never framed; only its own script runs
        var csp = response.Headers.GetValues("Content-Security-Policy").Single();
        csp.ShouldContain("frame-ancestors 'none'");
        csp.ShouldContain("'nonce-");
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
    }

    [Fact]
    public async Task The_login_page_is_translated()
    {
        var page = await fixture.Anonymous().GetStringAsync("/widgets/login?culture=de", Ct);
        page.ShouldContain("\"Diese Website darf sich nicht bei {0} anmelden\"");

        (await fixture.Anonymous().GetStringAsync("/widgets/login?culture=%22%3E%3Cscript%3E", Ct)).ShouldContain("\"This site may not sign in to {0}\"");
    }

    [Fact]
    public async Task The_frame_may_be_framed_and_posts_only_to_the_apps_own_pages()
    {
        await using var app = await fixture.StartAsync(new Dictionary<string, string?>
        {
            ["Coworkee:Widgets:PublicUrl"] = "https://api.example", ["Coworkee:Widgets:AppOrigins:0"] = "https://app.example/",
        });
        var response = await app.GetTestClient().GetAsync("/widgets/frame?tag=cw-test", Ct);
        var body = await response.Content.ReadAsStringAsync(Ct);

        response.Headers.GetValues("Content-Security-Policy").Single().ShouldContain("frame-ancestors 'self' https://api.example https://app.example");
        body.ShouldContain("\"parents\":[\"https://api.example\",\"https://app.example\"]");
        body.ShouldNotContain("'*'");
    }
}
