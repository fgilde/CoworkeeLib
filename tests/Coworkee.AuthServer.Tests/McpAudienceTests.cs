using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Coworkee.AuthServer.Clients;
using Coworkee.Contracts.Identity;
using Microsoft.AspNetCore.TestHost;

namespace Coworkee.AuthServer.Tests;

/// <summary>Tokens for the MCP server (RFC 8707): only the app's own MCP servers, bound to them, and refused by every other route of the API.</summary>
public sealed class McpAudienceTests(AuthApp app) : IAsyncLifetime
{
    private const string ChatGpt = "https://chatgpt.com/connector_platform_oauth_redirect";
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_resource_that_is_not_the_apps_mcp_server_is_refused()
    {
        var flow = new OidcFlow(app, "mcp", ChatGpt) { Scope = "openid offline_access test_api", Extra = { ["resource"] = "https://evil.test/mcp" } };
        await flow.LoginAsync("admin@acme.test", "Admin#12345", flow.AuthorizeUrl);

        var answer = await flow.FollowAsync(await flow.AuthorizeAsync());

        // checked before the client and its redirect URI: an error page, no redirect
        answer.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await answer.Content.ReadAsStringAsync(Ct)).ShouldContain("invalid_target");
    }

    [Fact]
    public async Task A_token_for_the_mcp_server_works_there_only_also_after_a_refresh()
    {
        var flow = new OidcFlow(app) { Extra = { ["resource"] = AuthApp.McpResource } };
        var tokens = await flow.SignInAsync("admin@acme.test", "Admin#12345");

        new JwtSecurityTokenHandler().ReadJwtToken(Access(tokens)).Audiences.ShouldBe([AuthApp.McpResource]);
        await ShouldWorkOnMcpOnlyAsync(Access(tokens));

        var refreshed = await flow.RefreshAsync(tokens);
        refreshed.StatusCode.ShouldBe(HttpStatusCode.OK);
        var again = Access(JsonDocument.Parse(await refreshed.Content.ReadAsStringAsync(Ct)).RootElement);
        new JwtSecurityTokenHandler().ReadJwtToken(again).Audiences.ShouldBe([AuthApp.McpResource]);
        await ShouldWorkOnMcpOnlyAsync(again);
    }

    [Fact]
    public async Task The_mcp_client_asks_the_users_consent_and_gets_tokens_for_the_mcp_server_only()
    {
        var flow = new OidcFlow(app, "mcp", ChatGpt) { Scope = "openid offline_access test_api" };
        await flow.LoginAsync("admin@acme.test", "Admin#12345", flow.AuthorizeUrl);
        var consent = await flow.FollowAsync(await flow.AuthorizeAsync());
        var page = consent.RequestMessage!.RequestUri!.PathAndQuery;
        page.ShouldStartWith("/Account/Consent");
        (await consent.Content.ReadAsStringAsync(Ct)).ShouldContain("data-testid=\"consent-mcp\"");

        var (allowed, _) = await flow.PostFormAsync(page, [], "Allow");
        var tokens = await flow.RedeemAsync(await flow.FollowAsync(allowed));

        new JwtSecurityTokenHandler().ReadJwtToken(Access(tokens)).Audiences.ShouldBe([AuthApp.McpResource]);
        await ShouldWorkOnMcpOnlyAsync(Access(tokens));
    }

    [Fact]
    public async Task A_self_registered_client_gets_tokens_for_the_mcp_server_only_and_its_name_is_marked_unverified()
    {
        var registered = await app.Browser().PostAsJsonAsync(DynamicRegistration.Path, new { client_name = "Claude", redirect_uris = new[] { ChatGpt } }, Ct);
        var clientId = (await registered.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("client_id").GetString()!;
        var flow = new OidcFlow(app, clientId, ChatGpt) { Scope = "openid test_api" };
        await flow.LoginAsync("admin@acme.test", "Admin#12345", flow.AuthorizeUrl);
        var consent = await flow.FollowAsync(await flow.AuthorizeAsync());
        var page = consent.RequestMessage!.RequestUri!.PathAndQuery;
        // the hint names where the registered client returns, not what the address bar says
        var forgedPage = page.Replace(Uri.EscapeDataString(Uri.EscapeDataString(ChatGpt)), Uri.EscapeDataString(Uri.EscapeDataString("https://evil.test/cb")), StringComparison.OrdinalIgnoreCase);
        forgedPage.ShouldNotBe(page);
        var forged = await flow.Browser.GetAsync(forgedPage, Ct);
        var html = await forged.Content.ReadAsStringAsync(Ct);
        var hint = System.Text.RegularExpressions.Regex.Match(html, "data-testid=\"consent-self-registered\">([^<]*)<").Groups[1].Value;
        hint.ShouldContain("not verified");
        hint.ShouldContain("chatgpt.com");
        hint.ShouldNotContain("evil.test");
        html.ShouldContain("data-testid=\"consent-mcp\"");
        // the API scope is the whole account: said so, not only its technical name
        html.ShouldContain("Everything you may do in");
        html.ShouldNotContain("data-testid=\"consent-local\"");

        var (allowed, _) = await flow.PostFormAsync(page, [], "Allow");
        var tokens = await flow.RedeemAsync(await flow.FollowAsync(allowed));

        await ShouldWorkOnMcpOnlyAsync(Access(tokens));
    }

    [Fact]
    public async Task A_self_registered_client_on_this_computer_gets_a_visible_warning()
    {
        const string local = "http://127.0.0.1:53123/callback";
        var registered = await app.Browser().PostAsJsonAsync(DynamicRegistration.Path, new { client_name = "Claude Code", redirect_uris = new[] { local } }, Ct);
        var clientId = (await registered.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("client_id").GetString()!;
        var flow = new OidcFlow(app, clientId, local) { Scope = "openid test_api" };
        await flow.LoginAsync("admin@acme.test", "Admin#12345", flow.AuthorizeUrl);

        var consent = await flow.FollowAsync(await flow.AuthorizeAsync());

        (await consent.Content.ReadAsStringAsync(Ct)).ShouldContain("data-testid=\"consent-local\"");
    }

    [Fact]
    public async Task Other_clients_without_a_resource_keep_the_apis_audience()
    {
        var tokens = await new OidcFlow(app).SignInAsync("admin@acme.test", "Admin#12345");

        new JwtSecurityTokenHandler().ReadJwtToken(Access(tokens)).Audiences.ShouldBe(["test_api"]);
        (await Bearer(Access(tokens)).GetAsync("/test/api", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Switched_off_registration_stops_the_clients_registered_before()
    {
        var registered = await app.Browser().PostAsJsonAsync(DynamicRegistration.Path, new { client_name = "Claude", redirect_uris = new[] { ChatGpt } }, Ct);
        var clientId = (await registered.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("client_id").GetString()!;
        await app.SetSettingAsync(ClientSettings.DynamicRegistration, "false");
        var flow = new OidcFlow(app, clientId, ChatGpt) { Scope = "openid test_api" };
        await flow.LoginAsync("admin@acme.test", "Admin#12345", flow.AuthorizeUrl);

        var answer = await flow.FollowAsync(await flow.AuthorizeAsync());

        answer.Headers.Location!.Query.ShouldContain("error=access_denied");
    }

    private async Task ShouldWorkOnMcpOnlyAsync(string token)
    {
        (await Bearer(token).GetAsync("/mcp", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await Bearer(token).GetAsync("/test/api", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await Bearer(token).GetAsync("/test/me", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private HttpClient Bearer(string token)
    {
        var client = app.App.GetTestClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static string Access(JsonElement tokens) => tokens.GetProperty("access_token").GetString()!;
}
