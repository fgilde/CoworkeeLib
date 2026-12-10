using System.Net;
using System.Net.Http.Json;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Settings;
using Coworkee.Contracts.Widgets;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Widgets.Server.Tests;

public sealed class WidgetCorsTests(WidgetsApp fixture) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await fixture.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => fixture.As(_setup.AdminUserId, _setup.TenantId);

    private async Task<HttpResponseMessage> PreflightAsync(string origin, string path = "/api/v1/widgets", string method = "GET")
    {
        using var request = new HttpRequestMessage(HttpMethod.Options, path);
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", method);
        return await fixture.Anonymous().SendAsync(request, Ct);
    }

    private async Task<string?> AllowedOriginAsync(string origin) =>
        (await PreflightAsync(origin)).Headers.TryGetValues("Access-Control-Allow-Origin", out var values) ? values.Single() : null;

    private static Task<HttpResponseMessage> SetAsync(HttpClient client, string name, string value) =>
        client.PutAsJsonAsync("/api/v1/settings/global", new SetSettingsRequest(new Dictionary<string, string?> { [name] = value }), Ct);

    [Fact]
    public async Task A_listed_origin_is_allowed_at_once_after_the_setting_changes()
    {
        const string site = "https://site.example";
        (await AllowedOriginAsync(site)).ShouldBeNull();

        (await SetAsync(Admin, WidgetSettingNames.Origins, site)).EnsureSuccessStatusCode();

        (await AllowedOriginAsync(site)).ShouldBe(site);
        (await AllowedOriginAsync("https://other.example")).ShouldBeNull();

        (await SetAsync(Admin, WidgetSettingNames.Origins, "")).EnsureSuccessStatusCode();
        (await AllowedOriginAsync(site)).ShouldBeNull();
    }

    [Fact]
    public async Task A_publishable_keys_origins_are_allowed_until_it_is_revoked()
    {
        const string shop = "https://shop.example";
        (await AllowedOriginAsync(shop)).ShouldBeNull();

        var scope = (await Admin.GetFromJsonAsync<PermissionGroupDto[]>("/api/v1/identity/api-keys/scopes?kind=Publishable", Ct))!.SelectMany(g => g.Permissions).First().Name;
        var created = await Admin.PostAsJsonAsync("/api/v1/identity/api-keys",
            new CreateApiKeyRequest("Shop", null, DateTimeOffset.UtcNow.AddDays(30), [scope], ApiKeyKind.Publishable, [shop]), Ct);
        created.EnsureSuccessStatusCode();
        var key = (await created.Content.ReadFromJsonAsync<CreatedApiKeyDto>(Ct))!.Key;

        (await AllowedOriginAsync(shop)).ShouldBe(shop);

        (await Admin.PostAsync($"/api/v1/identity/api-keys/{key.Id}/revoke", null, Ct)).EnsureSuccessStatusCode();

        (await AllowedOriginAsync(shop)).ShouldBeNull();
    }

    [Fact]
    public async Task Setting_the_origins_needs_the_settings_permission()
    {
        var user = fixture.As(await WidgetsApp.UserAsync(Admin), _setup.TenantId);
        (await SetAsync(user, WidgetSettingNames.Origins, "https://site.example")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await AllowedOriginAsync("https://site.example")).ShouldBeNull();

        var ranges = await SetAsync(Admin, WidgetSettingNames.AllowedIpRanges, "203.0.113.0/24\nnope");
        ranges.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ranges.Content.ReadAsStringAsync(Ct)).ShouldContain("'nope' is not an IP address or range.");

        var origins = await SetAsync(Admin, WidgetSettingNames.Origins, "https://site.example\nftp://a");
        origins.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await origins.Content.ReadAsStringAsync(Ct)).ShouldContain("'ftp://a' is no site address like https://shop.example.com.");
        (await AllowedOriginAsync("https://site.example")).ShouldBeNull();
    }

    [Fact]
    public async Task The_hub_allows_listed_origins_with_credentials()
    {
        const string site = "https://hub.example";
        (await SetAsync(Admin, WidgetSettingNames.Origins, site)).EnsureSuccessStatusCode();

        var response = await PreflightAsync(site, "/hubs/realtime/negotiate", "POST");

        response.Headers.GetValues("Access-Control-Allow-Origin").ShouldBe([site]);
        response.Headers.GetValues("Access-Control-Allow-Credentials").ShouldBe(["true"]);
        (await PreflightAsync("https://other.example", "/hubs/realtime/negotiate", "POST")).Headers.Contains("Access-Control-Allow-Origin").ShouldBeFalse();
    }

    [Fact]
    public async Task The_anonymous_policy_takes_any_origin_unless_only_listed()
    {
        const string site = "https://site.example";
        (await SetAsync(Admin, WidgetSettingNames.Origins, site)).EnsureSuccessStatusCode();
        (await AnonymousPolicyAsync()).IsOriginAllowed("https://other.example").ShouldBeTrue();

        (await SetAsync(Admin, WidgetSettingNames.OnlyListedOrigins, "true")).EnsureSuccessStatusCode();
        var policy = await AnonymousPolicyAsync();
        policy.IsOriginAllowed("https://other.example").ShouldBeFalse();
        policy.IsOriginAllowed(site).ShouldBeTrue();
        policy.SupportsCredentials.ShouldBeFalse();
    }

    [Fact]
    public async Task Erasing_a_user_drops_the_origins_of_his_publishable_keys_at_once()
    {
        const string shop = "https://erased.example";
        var scope = (await Admin.GetFromJsonAsync<PermissionGroupDto[]>("/api/v1/identity/api-keys/scopes?kind=Publishable", Ct))!.SelectMany(g => g.Permissions).First().Name;
        var role = await (await Admin.PostAsJsonAsync("/api/v1/identity/roles", new RoleRequest("Publisher", null), Ct)).Content.ReadFromJsonAsync<Guid>(Ct);
        (await Admin.PutAsJsonAsync($"/api/v1/identity/permissions/grants/Role/{role}", new NameListRequest([ApiKeyPermissions.CreatePublishable, scope]), Ct)).EnsureSuccessStatusCode();
        var userId = await WidgetsApp.UserAsync(Admin);
        (await Admin.PutAsJsonAsync($"/api/v1/identity/users/{userId}/roles", new IdListRequest([role]), Ct)).EnsureSuccessStatusCode();
        (await fixture.As(userId, _setup.TenantId).PostAsJsonAsync("/api/v1/identity/api-keys",
            new CreateApiKeyRequest("Shop", null, DateTimeOffset.UtcNow.AddDays(30), [scope], ApiKeyKind.Publishable, [shop]), Ct)).EnsureSuccessStatusCode();
        (await AllowedOriginAsync(shop)).ShouldBe(shop);

        (await Admin.DeleteAsync($"/api/v1/identity/users/{userId}", Ct)).EnsureSuccessStatusCode();

        (await AllowedOriginAsync(shop)).ShouldBeNull();
    }

    [Fact]
    public async Task A_stored_unreadable_ip_range_list_closes_only_the_anonymous_widgets()
    {
        const string site = "https://site.example";
        (await SetAsync(Admin, WidgetSettingNames.Origins, site)).EnsureSuccessStatusCode();
        // around the setting's check, as an import or an old version might have stored it
        await using (var scope = fixture.App.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<WidgetsTestDbContext>();
            db.Add(new Coworkee.Settings.SettingValue { Name = WidgetSettingNames.AllowedIpRanges, Scope = SettingScope.Global, Value = "203.0.113.0/24\nnope" });
            await db.SaveChangesAsync(Ct);
        }

        (await AllowedOriginAsync(site)).ShouldBe(site);
        using var anonymous = new HttpRequestMessage(HttpMethod.Get, "/test/anon");
        anonymous.Headers.Add("Origin", site);
        (await fixture.Anonymous().SendAsync(anonymous, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    private async Task<CorsPolicy> AnonymousPolicyAsync()
    {
        await using var scope = fixture.App.Services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<ICorsPolicyProvider>().GetPolicyAsync(new DefaultHttpContext(), WidgetCors.Anonymous))!;
    }
}
