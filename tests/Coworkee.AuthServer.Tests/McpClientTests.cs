using System.IdentityModel.Tokens.Jwt;
using Coworkee.AuthServer.Clients;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.AuthServer.Tests;

/// <summary>The client the auth server creates for remote MCP clients (ChatGPT, Claude) that take a client id.</summary>
public sealed class McpClientTests(AuthApp app) : IAsyncLifetime
{
    private const string ChatGpt = "https://chatgpt.com/connector_platform_oauth_redirect";
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_mcp_client_is_public_with_pkce_the_callbacks_of_chatgpt_and_claude_and_the_api_scope()
    {
        var mcp = await ClientAsync("mcp");

        mcp.ClientType.ShouldBe("public");
        mcp.Managed.ShouldBeFalse();
        mcp.RedirectUris.ShouldBe(McpClientOptions.DefaultRedirectUris, ignoreOrder: true);
        mcp.GrantTypes.ShouldBe([ClientGrantTypes.AuthorizationCode, ClientGrantTypes.RefreshToken], ignoreOrder: true);
        // the API scope named like its resource; its alias Shop and the tools' rabbitmq-admin are not the API
        mcp.Scopes.ShouldBe(["email", "profile", "test_api"], ignoreOrder: true);
        mcp.ShowInLauncher.ShouldBeFalse();
        mcp.ConsentType.ShouldBe("explicit");
    }

    [Fact]
    public async Task Chatgpt_signs_a_user_in_with_the_mcp_client_and_the_mcp_servers_resource()
    {
        var flow = new OidcFlow(app, "mcp", ChatGpt) { Scope = "openid profile email offline_access test_api", Extra = { ["resource"] = AuthApp.McpResource } };
        await flow.LoginAsync("admin@acme.test", "Admin#12345", flow.AuthorizeUrl);
        // any MCP server may name the mcp client: the user confirms each connection
        var consent = await flow.FollowAsync(await flow.AuthorizeAsync());
        var page = consent.RequestMessage!.RequestUri!.PathAndQuery;
        page.ShouldStartWith("/Account/Consent");
        var (allowed, _) = await flow.PostFormAsync(page, [], "Allow");

        var tokens = await flow.RedeemAsync(await flow.FollowAsync(allowed));

        new JwtSecurityTokenHandler().ReadJwtToken(tokens.GetProperty("access_token").GetString()).Audiences.ShouldBe([AuthApp.McpResource]);
        tokens.TryGetProperty("refresh_token", out _).ShouldBeTrue();
    }

    [Fact]
    public async Task An_administrators_changes_and_clients_made_by_hand_survive_the_next_start()
    {
        var mcp = await ClientAsync("mcp");
        await SendAsync(new UpdateClient(mcp.Id, new ClientRequest("mcp", "Our MCP", "public", "explicit", [ChatGpt], [],
            [ClientGrantTypes.AuthorizationCode, ClientGrantTypes.RefreshToken], ["openid", "test_api"])));
        await SendAsync(new CreateClient(new ClientRequest("chatgpt-mcp", "ChatGPT", "public", "implicit", [ChatGpt], [],
            [ClientGrantTypes.AuthorizationCode, ClientGrantTypes.RefreshToken], ["openid", "test_api"])));

        await app.App.Services.GetRequiredService<AuthClientSeeder>().SeedAsync(Ct);

        var kept = await ClientAsync("mcp");
        kept.DisplayName.ShouldBe("Our MCP");
        kept.ConsentType.ShouldBe("explicit");
        kept.RedirectUris.ShouldBe([ChatGpt]);
        (await ClientAsync("chatgpt-mcp")).DisplayName.ShouldBe("ChatGPT");
    }

    [Fact]
    public async Task A_deleted_mcp_client_comes_back_at_the_next_start()
    {
        (await SendAsync(new DeleteClient((await ClientAsync("mcp")).Id))).IsSuccess.ShouldBeTrue();

        await app.App.Services.GetRequiredService<AuthClientSeeder>().SeedAsync(Ct);

        (await ClientAsync("mcp")).RedirectUris.ShouldContain(ChatGpt);
    }

    [Fact]
    public void Configured_scopes_and_redirect_uris_replace_the_defaults()
    {
        var options = new AuthServerOptions { ApiScopes = { ["app_api"] = "app_api" } };
        var descriptor = AuthClientSeeder.DescribeMcp(new McpClientOptions { ClientId = "ai", RedirectUris = ["https://x.test/cb"], Scopes = ["reports"] }, options);

        descriptor.ClientId.ShouldBe("ai");
        descriptor.RedirectUris.Select(u => u.AbsoluteUri).ShouldBe(["https://x.test/cb"]);
        descriptor.Permissions.ShouldContain("scp:reports");
        descriptor.Permissions.ShouldNotContain("scp:app_api");
    }

    [Fact]
    public async Task The_mcp_page_gets_the_addresses_of_the_auth_server_the_client_and_the_registration()
    {
        var oauth = (await SendAsync(new GetMcpOAuth())).Value!;

        oauth.Issuer.ShouldBe("http://localhost/");
        oauth.AuthorizationUrl.ShouldBe("http://localhost/connect/authorize");
        oauth.TokenUrl.ShouldBe("http://localhost/connect/token");
        oauth.UserInfoUrl.ShouldBe("http://localhost/connect/userinfo");
        oauth.DiscoveryUrl.ShouldBe("http://localhost/.well-known/openid-configuration");
        oauth.Scopes.ShouldBe(["test_api", "offline_access"]);
        oauth.OidcScopes.ShouldBe(["openid", "profile", "email"]);
        oauth.ClientId.ShouldBe("mcp");
        oauth.RegistrationUrl.ShouldBe("http://localhost/connect/register");

        // switched off and deleted: the page offers neither
        await app.SetSettingAsync(ClientSettings.DynamicRegistration, "false");
        await app.App.Services.GetRequiredService<Microsoft.Extensions.Caching.Hybrid.HybridCache>().RemoveByTagAsync("coworkee:settings", Ct);
        (await SendAsync(new DeleteClient((await ClientAsync("mcp")).Id))).IsSuccess.ShouldBeTrue();
        var off = (await SendAsync(new GetMcpOAuth())).Value!;
        off.ClientId.ShouldBeNull();
        off.RegistrationUrl.ShouldBeNull();
    }

    // every user opening the API keys page would otherwise call the auth server
    [Fact]
    public async Task The_metadata_is_read_once_for_many_requests()
    {
        await SendAsync(new GetMcpOAuth());
        var reads = app.MetadataReads;

        for (var i = 0; i < 5; i++)
        {
            (await SendAsync(new GetMcpOAuth())).Value!.RegistrationUrl.ShouldBe("http://localhost/connect/register");
        }

        app.MetadataReads.ShouldBe(reads);
    }

    // any signed-in user may ask: every value is in the anonymous metadata anyway
    [Fact]
    public async Task Any_signed_in_user_gets_the_values()
    {
        var response = await app.Browser().GetAsync("/api/v1/identity/mcp-oauth", Ct);

        response.StatusCode.ShouldBeOneOf(System.Net.HttpStatusCode.Unauthorized, System.Net.HttpStatusCode.Redirect, System.Net.HttpStatusCode.Found);
        (await OidcFlow.SendAsync(app, Guid.NewGuid(), _setup.TenantId, new GetMcpOAuth())).IsSuccess.ShouldBeTrue();
    }

    private async Task<ClientDto> ClientAsync(string clientId) => (await SendAsync(new GetClients())).Value.Single(c => c.ClientId == clientId);

    private Task<T> SendAsync<T>(Coworkee.Application.Messaging.IRequest<T> request) => OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId, request);
}
