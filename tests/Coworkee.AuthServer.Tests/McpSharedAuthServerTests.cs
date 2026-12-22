using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;

namespace Coworkee.AuthServer.Tests;

/// <summary>An auth server shared with another app (its MCP server at another address) and an API scope whose resource is an address.</summary>
public sealed class AuthAppSharingTheAuthServer : AuthApp
{
    public const string OtherMcpResource = "https://other.test/mcp";

    public const string ApiAddress = "https://api.test/";

    protected override IReadOnlyDictionary<string, string?> MoreSettings => new Dictionary<string, string?>
    {
        ["Coworkee:Auth:McpResources:1"] = OtherMcpResource,
        ["Coworkee:Auth:ApiScopes:test_api"] = ApiAddress,
    };
}

public sealed class McpSharedAuthServerTests(AuthAppSharingTheAuthServer app) : IClassFixture<AuthAppSharingTheAuthServer>, IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // this API takes the tokens for its own MCP addresses only, not those of another app of the same auth server
    [Fact]
    public async Task A_token_for_another_apps_mcp_server_is_refused()
    {
        var tokens = await new OidcFlow(app) { Extra = { ["resource"] = AuthAppSharingTheAuthServer.OtherMcpResource } }.SignInAsync("admin@acme.test", "Admin#12345");

        new JwtSecurityTokenHandler().ReadJwtToken(Access(tokens)).Audiences.ShouldBe([AuthAppSharingTheAuthServer.OtherMcpResource]);
        (await Bearer(Access(tokens)).GetAsync("/mcp", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    // an address as API audience is no MCP server: the client refreshes as before, and the token is no MCP token
    [Fact]
    public async Task A_client_whose_api_scope_is_an_address_refreshes_and_its_token_is_no_mcp_token()
    {
        var flow = new OidcFlow(app);
        var tokens = await flow.SignInAsync("admin@acme.test", "Admin#12345");

        var refreshed = await flow.RefreshAsync(tokens);

        refreshed.StatusCode.ShouldBe(HttpStatusCode.OK, await refreshed.Content.ReadAsStringAsync(Ct));
        var access = Access(JsonDocument.Parse(await refreshed.Content.ReadAsStringAsync(Ct)).RootElement);
        new JwtSecurityTokenHandler().ReadJwtToken(access).Audiences.ShouldBe([AuthAppSharingTheAuthServer.ApiAddress]);
        (await Bearer(access).GetAsync("/mcp", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private HttpClient Bearer(string token)
    {
        var client = app.App.GetTestClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static string Access(JsonElement tokens) => tokens.GetProperty("access_token").GetString()!;
}
