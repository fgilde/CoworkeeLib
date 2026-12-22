using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Coworkee.Application.Retention;
using Coworkee.AuthServer.Clients;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Identity;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.AuthServer.Tests;

/// <summary>OAuth dynamic client registration (RFC 7591) for MCP clients: public clients with PKCE and the allowed redirect URIs only.</summary>
public sealed class DynamicRegistrationTests(AuthApp app) : IAsyncLifetime
{
    private const string ChatGpt = "https://chatgpt.com/connector_platform_oauth_redirect";
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Chatgpt_registers_a_public_client_and_signs_a_user_in_after_the_consent()
    {
        var response = await RegisterAsync(new { client_name = "ChatGPT\u0007  Connector\n", redirect_uris = new[] { ChatGpt }, token_endpoint_auth_method = "none",
            grant_types = new[] { "authorization_code", "refresh_token" }, response_types = new[] { "code" } });

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        var clientId = body.RootElement.GetProperty("client_id").GetString()!;
        clientId.ShouldStartWith("dcr_");
        body.RootElement.TryGetProperty("client_secret", out _).ShouldBeFalse();
        body.RootElement.GetProperty("client_name").GetString().ShouldBe("ChatGPT Connector");
        body.RootElement.GetProperty("token_endpoint_auth_method").GetString().ShouldBe("none");
        body.RootElement.GetProperty("scope").GetString()!.Split(' ').ShouldBe(["openid", "profile", "email", "offline_access", "test_api"], ignoreOrder: true);

        var listed = (await OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId, new GetClients())).Value.Single(c => c.ClientId == clientId);
        listed.ClientType.ShouldBe("public");
        listed.ConsentType.ShouldBe("explicit");
        listed.Managed.ShouldBeFalse();
        listed.Registration!.Origin.ShouldBe("chatgpt.com");

        // no consent bypass: the user sees the client's own name and where the answer goes
        var flow = new OidcFlow(app, clientId, ChatGpt) { Scope = "openid profile offline_access test_api", Extra = { ["resource"] = "https://app.test/mcp" } };
        await flow.LoginAsync("admin@acme.test", "Admin#12345", flow.AuthorizeUrl);
        var consent = await flow.FollowAsync(await flow.AuthorizeAsync());
        var page = consent.RequestMessage!.RequestUri!.PathAndQuery;
        page.ShouldStartWith("/Account/Consent");
        var html = await consent.Content.ReadAsStringAsync(Ct);
        html.ShouldContain("ChatGPT Connector");
        html.ShouldContain("data-testid=\"consent-self-registered\"");
        html.ShouldContain("chatgpt.com");
        var (allowed, _) = await flow.PostFormAsync(page, [], "Allow");
        var tokens = await flow.RedeemAsync(await flow.FollowAsync(allowed));
        new JwtSecurityTokenHandler().ReadJwtToken(tokens.GetProperty("access_token").GetString()).Audiences.ShouldBe([AuthApp.McpResource]);
        tokens.TryGetProperty("refresh_token", out _).ShouldBeTrue();
    }

    [Fact]
    public async Task Without_pkce_the_registered_client_gets_no_code()
    {
        var clientId = await RegisteredAsync(ChatGpt);
        var flow = new OidcFlow(app, clientId, ChatGpt) { Scope = "openid test_api" };
        await flow.LoginAsync("admin@acme.test", "Admin#12345", flow.AuthorizeUrl);

        var url = System.Text.RegularExpressions.Regex.Replace(flow.AuthorizeUrl, "&code_challenge(_method)?=[^&]*", string.Empty);
        var response = await flow.Browser.GetAsync(url, Ct);

        (response.Headers.Location?.ToString() ?? await response.Content.ReadAsStringAsync(Ct)).ShouldContain("code_challenge");
    }

    [Theory]
    [InlineData("http://127.0.0.1:53123/callback")]
    [InlineData("http://localhost:8080/cb")]
    [InlineData("http://[::1]:9000/callback")]
    [InlineData("https://claude.ai/api/mcp/auth_callback")]
    public async Task Claude_and_local_clients_on_any_port_register(string redirectUri)
    {
        (await RegisterAsync(new { client_name = "Claude", redirect_uris = new[] { redirectUri } })).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Theory]
    [InlineData("https://evil.test/callback")]
    [InlineData("https://chatgpt.com/connector_platform_oauth_redirect/../steal")]
    [InlineData("https://chatgpt.com/other")]
    [InlineData("http://chatgpt.com/connector_platform_oauth_redirect")]
    [InlineData("https://localhost:8080/cb")]
    [InlineData("http://localhost.evil.test/cb")]
    [InlineData("http://192.168.1.10:8080/cb")]
    [InlineData("http://user@localhost:8080/cb")]
    [InlineData("http://localhost:8080/cb#fragment")]
    // the allowlist compares exact strings: no case, default port or escape the Uri class would forgive
    [InlineData("https://CHATGPT.com/connector_platform_oauth_redirect")]
    [InlineData("https://chatgpt.com:443/connector_platform_oauth_redirect")]
    [InlineData("https://chatgpt.com/connector_platform_oauth_%72edirect")]
    [InlineData("http://localhost:8080/a/../cb")]
    [InlineData("http://localhost:8080/a/%2e%2e/cb")]
    [InlineData("http://localhost:8080/a\\cb")]
    [InlineData("not an address")]
    public async Task Other_redirect_uris_are_refused(string redirectUri)
    {
        var response = await RegisterAsync(new { client_name = "X", redirect_uris = new[] { ChatGpt, redirectUri } });

        await ShouldRefuseAsync(response, "invalid_redirect_uri");
    }

    [Fact]
    public async Task Without_redirect_uris_nothing_registers()
    {
        await ShouldRefuseAsync(await RegisterAsync(new { client_name = "X" }), "invalid_redirect_uri");
        await ShouldRefuseAsync(await RegisterAsync(new { redirect_uris = Enumerable.Repeat(ChatGpt, DynamicRegistration.MaxRedirectUris + 1).ToArray() }), "invalid_redirect_uri");
    }

    [Theory]
    [InlineData("""{"redirect_uris":["https://chatgpt.com/connector_platform_oauth_redirect"],"token_endpoint_auth_method":"client_secret_basic"}""")]
    [InlineData("""{"redirect_uris":["https://chatgpt.com/connector_platform_oauth_redirect"],"token_endpoint_auth_method":"client_secret_post"}""")]
    [InlineData("""{"redirect_uris":["https://chatgpt.com/connector_platform_oauth_redirect"],"grant_types":["client_credentials"]}""")]
    [InlineData("""{"redirect_uris":["https://chatgpt.com/connector_platform_oauth_redirect"],"grant_types":["authorization_code","implicit"]}""")]
    [InlineData("""{"redirect_uris":["https://chatgpt.com/connector_platform_oauth_redirect"],"response_types":["token"]}""")]
    [InlineData("""{"redirect_uris":["https://chatgpt.com/connector_platform_oauth_redirect"],"scope":"openid roles"}""")]
    [InlineData("""{"redirect_uris":["https://chatgpt.com/connector_platform_oauth_redirect"],"scope":"rabbitmq-admin"}""")]
    [InlineData("""not json""")]
    [InlineData("""[1,2]""")]
    public async Task Confidential_clients_other_grants_and_other_scopes_are_refused(string json)
    {
        using var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");

        var response = await app.Browser().PostAsync(DynamicRegistration.Path, content, Ct);

        await ShouldRefuseAsync(response, "invalid_client_metadata");
    }

    [Fact]
    public async Task Both_discovery_documents_name_the_endpoint_and_public_clients()
    {
        foreach (var path in new[] { "/.well-known/openid-configuration", "/.well-known/oauth-authorization-server" })
        {
            using var discovery = JsonDocument.Parse(await app.Browser().GetStringAsync(path, Ct));
            discovery.RootElement.GetProperty("registration_endpoint").GetString().ShouldBe("http://localhost/connect/register");
            discovery.RootElement.GetProperty("token_endpoint_auth_methods_supported").EnumerateArray().Select(m => m.GetString()).ShouldContain("none");
        }
    }

    [Fact]
    public async Task Switched_off_by_the_administrators_the_endpoint_is_gone_and_unnamed()
    {
        await app.SetSettingAsync(ClientSettings.DynamicRegistration, "false");
        await app.App.Services.GetRequiredService<HybridCache>().RemoveByTagAsync("coworkee:settings", Ct);

        (await RegisterAsync(new { redirect_uris = new[] { ChatGpt } })).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        foreach (var path in new[] { "/.well-known/openid-configuration", "/.well-known/oauth-authorization-server" })
        {
            using var discovery = JsonDocument.Parse(await app.Browser().GetStringAsync(path, Ct));
            discovery.RootElement.TryGetProperty("registration_endpoint", out _).ShouldBeFalse();
        }
    }

    [Fact]
    public async Task Without_the_apps_option_the_setting_turns_nothing_on()
    {
        // the setting is on by default; without the option it is not even read
        var services = new ServiceCollection()
            .AddSingleton(Microsoft.Extensions.Options.Options.Create(new AuthServerOptions()))
            .BuildServiceProvider();

        (await DynamicRegistration.IsOnAsync(services, Ct)).ShouldBeFalse();
        new DynamicClientRegistrationOptions().Enabled.ShouldBeFalse();
    }

    [Fact]
    public void The_endpoint_is_rate_limited_with_its_own_policy_not_the_sign_in_pages_and_takes_small_requests_only()
    {
        var endpoint = app.App.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Single(e => e.RoutePattern.RawText == DynamicRegistration.Path);

        endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>()!.PolicyName.ShouldBe(Coworkee.AspNetCore.RateLimiting.CoworkeeRateLimitOptions.ClientRegistration);
        endpoint.Metadata.GetMetadata<IRequestSizeLimitMetadata>()!.MaxRequestBodySize.ShouldBe(DynamicRegistration.MaxBodyBytes);
    }

    [Theory]
    [InlineData(null, "MCP client")]
    [InlineData("   ", "MCP client")]
    [InlineData("Claude\r\n\tDesktop", "Claude Desktop")]
    [InlineData("A\u202Eevil\u200B", "Aevil")]
    public void Names_keep_printable_characters_only(string? requested, string expected)
    {
        DynamicRegistration.Name(requested).ShouldBe(expected);
        DynamicRegistration.Name(new string('x', 500)).Length.ShouldBe(DynamicRegistration.MaxNameLength);
    }

    [Fact]
    public async Task The_retention_removes_self_registered_clients_nobody_used_and_keeps_the_others()
    {
        // the retention alone: registrations leave the old unused ones
        Registration.UnusedFor = TimeSpan.FromDays(365);
        app.Clock.Shift = TimeSpan.FromDays(-40);
        var unused = await RegisteredAsync(ChatGpt);
        var used = await RegisteredAsync(ChatGpt);
        var adopted = await RegisteredAsync(ChatGpt);
        app.Clock.Shift = TimeSpan.Zero;
        // an administrator renames one: it is his now
        var mine = (await OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId, new GetClients())).Value.Single(c => c.ClientId == adopted);
        (await OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId, new UpdateClient(mine.Id, new ClientRequest(
            mine.ClientId, "Our ChatGPT", mine.ClientType, mine.ConsentType, mine.RedirectUris, mine.PostLogoutRedirectUris, mine.GrantTypes, mine.Scopes)))).IsSuccess.ShouldBeTrue();
        var recent = await RegisteredAsync(ChatGpt);
        await UseAsync(used);

        await using var scope = app.App.Services.CreateAsyncScope();
        var target = scope.ServiceProvider.GetServices<IRetentionTarget>().Single(t => t.Key == "auth-dynamic-clients");
        target.DefaultDays.ShouldBe(30);
        var before = DateTimeOffset.UtcNow.AddDays(-30);
        (await target.CountAsync(before, Ct)).ShouldBe(1);
        (await target.DeleteAsync(before, Ct)).ShouldBe(1);

        var left = (await OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId, new GetClients())).Value.Select(c => c.ClientId).ToList();
        left.ShouldNotContain(unused);
        left.ShouldContain(used);
        left.ShouldContain(recent);
        left.ShouldContain("mcp");
        left.ShouldContain(AuthApp.ClientId);
        left.ShouldContain(adopted);
        (await OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId, new GetClients())).Value.Single(c => c.ClientId == adopted).Registration!.Adopted.ShouldBeTrue();
    }

    // a flood of registrations cannot lock the real connectors out: at the limit the oldest client nobody used makes room
    [Fact]
    public async Task At_the_limit_the_oldest_unused_client_makes_room_and_only_clients_in_use_give_503()
    {
        Registration.MaxClients = 2;
        var oldest = await RegisteredAsync(ChatGpt);
        app.Clock.Shift = TimeSpan.FromSeconds(1);
        var second = await RegisteredAsync(ChatGpt);
        app.Clock.Shift = TimeSpan.FromSeconds(2);

        var third = await RegisteredAsync(ChatGpt);

        var left = await ClientIdsAsync();
        left.ShouldNotContain(oldest);
        left.ShouldContain(second);
        left.ShouldContain(third);

        await UseAsync(second);
        await UseAsync(third);
        var refused = await RegisterAsync(new { client_name = "ChatGPT", redirect_uris = new[] { ChatGpt } });
        refused.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        (await refused.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("error").GetString().ShouldBe("temporarily_unavailable");
    }

    [Fact]
    public async Task A_connection_nobody_finished_goes_after_a_day()
    {
        app.Clock.Shift = TimeSpan.FromHours(-25);
        var abandoned = await RegisteredAsync(ChatGpt);
        var used = await RegisteredAsync(ChatGpt);
        await UseAsync(used);
        app.Clock.Shift = TimeSpan.FromHours(-1);
        var pending = await RegisteredAsync(ChatGpt);
        app.Clock.Shift = TimeSpan.Zero;

        await RegisteredAsync(ChatGpt);

        var left = await ClientIdsAsync();
        left.ShouldNotContain(abandoned);
        left.ShouldContain(used);
        left.ShouldContain(pending);
    }

    private DynamicClientRegistrationOptions Registration =>
        app.App.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<AuthServerOptions>>().Value.DynamicRegistration;

    private async Task<List<string>> ClientIdsAsync() =>
        [.. (await OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId, new GetClients())).Value.Select(c => c.ClientId)];

    // a user allows the client and it redeems its code: a client in use
    private async Task UseAsync(string clientId)
    {
        var flow = new OidcFlow(app, clientId, ChatGpt) { Scope = "openid test_api" };
        await flow.LoginAsync("admin@acme.test", "Admin#12345", flow.AuthorizeUrl);
        var (allowed, _) = await flow.PostFormAsync((await flow.FollowAsync(await flow.AuthorizeAsync())).RequestMessage!.RequestUri!.PathAndQuery, [], "Allow");
        await flow.RedeemAsync(await flow.FollowAsync(allowed));
    }


    [Fact]
    public async Task Administrators_delete_a_self_registered_client()
    {
        var clientId = await RegisteredAsync(ChatGpt);
        var client = (await OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId, new GetClients())).Value.Single(c => c.ClientId == clientId);

        (await OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId, new DeleteClient(client.Id))).IsSuccess.ShouldBeTrue();

        (await OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId, new GetClients())).Value.ShouldNotContain(c => c.ClientId == clientId);
    }

    private async Task<string> RegisteredAsync(string redirectUri)
    {
        var response = await RegisterAsync(new { client_name = "ChatGPT", redirect_uris = new[] { redirectUri } });
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("client_id").GetString()!;
    }

    private Task<HttpResponseMessage> RegisterAsync(object metadata) => app.Browser().PostAsJsonAsync(DynamicRegistration.Path, metadata, Ct);

    private static async Task ShouldRefuseAsync(HttpResponseMessage response, string error)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("error").GetString().ShouldBe(error);
    }
}
