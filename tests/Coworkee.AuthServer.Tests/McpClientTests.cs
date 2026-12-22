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
    }

    [Fact]
    public async Task Chatgpt_signs_a_user_in_with_the_mcp_client_and_the_mcp_servers_resource()
    {
        var flow = new OidcFlow(app, "mcp", ChatGpt) { Scope = "openid profile email offline_access test_api", Extra = { ["resource"] = "https://app.test/mcp" } };

        var tokens = await flow.SignInAsync("admin@acme.test", "Admin#12345");

        new JwtSecurityTokenHandler().ReadJwtToken(tokens.GetProperty("access_token").GetString()).Audiences.ShouldContain("test_api");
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

    private async Task<ClientDto> ClientAsync(string clientId) => (await SendAsync(new GetClients())).Value.Single(c => c.ClientId == clientId);

    private Task<T> SendAsync<T>(Coworkee.Application.Messaging.IRequest<T> request) => OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId, request);
}
