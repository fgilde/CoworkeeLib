using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using Coworkee.Contracts.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Bff.Tests;

public sealed class TokenRefreshTests : IAsyncDisposable
{
    private WebApplication? _app;

    [Fact]
    public async Task Expired_session_with_rejected_refresh_signs_out()
    {
        var browser = await StartAsync(new StubTokenEndpoint(HttpStatusCode.BadRequest, """{"error":"invalid_grant"}"""));

        var user = await browser.GetFromJsonAsync<BffUserDto>("/bff/user", TestContext.Current.CancellationToken);

        user!.IsAuthenticated.ShouldBeFalse();
    }

    [Fact]
    public async Task Expired_session_is_refreshed()
    {
        var endpoint = new StubTokenEndpoint(HttpStatusCode.OK, """{"access_token":"new-access","refresh_token":"new-refresh","expires_in":900}""");
        var browser = await StartAsync(endpoint);

        var user = await browser.GetFromJsonAsync<BffUserDto>("/bff/user", TestContext.Current.CancellationToken);

        user!.IsAuthenticated.ShouldBeTrue();
        user.SystemTenant.ShouldBe(false);
        endpoint.Calls.ShouldBe(1);
        (await browser.GetStringAsync("/test/token", TestContext.Current.CancellationToken)).ShouldBe("t:new-access");
    }

    [Fact]
    public async Task Logout_ends_the_local_session_and_returns_the_identity_provider_end_session_url()
    {
        var browser = await StartAsync(new StubTokenEndpoint(HttpStatusCode.OK, """{"access_token":"a","refresh_token":"r","expires_in":900}"""));
        using var request = new HttpRequestMessage(HttpMethod.Post, "/bff/logout");
        request.Headers.Add("X-CSRF", "1");

        var response = await browser.SendAsync(request, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var logout = await response.Content.ReadFromJsonAsync<BffLogoutDto>(TestContext.Current.CancellationToken);
        logout!.Redirect.ShouldStartWith("https://auth.test/connect/endsession");
        (await browser.GetFromJsonAsync<BffUserDto>("/bff/user", TestContext.Current.CancellationToken))!.IsAuthenticated.ShouldBeFalse();
    }

    [Fact]
    public async Task Session_ends_when_the_api_refuses_its_token()
    {
        var browser = await StartAsync(new StubTokenEndpoint(HttpStatusCode.OK, """{"access_token":"a","refresh_token":"r","expires_in":900}"""),
            new StubTokenEndpoint(HttpStatusCode.Unauthorized, "{}"));

        var response = await browser.GetAsync("/api/v1/identity/me", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await browser.GetFromJsonAsync<BffUserDto>("/bff/user", TestContext.Current.CancellationToken))!.IsAuthenticated.ShouldBeFalse();
    }

    [Fact]
    public async Task Session_stays_when_the_api_asks_for_a_fresh_sign_in()
    {
        var browser = await StartAsync(new StubTokenEndpoint(HttpStatusCode.OK, """{"access_token":"a","refresh_token":"r","expires_in":900}"""),
            new StubTokenEndpoint(HttpStatusCode.Unauthorized, "{}", StepUp.Challenge));

        var response = await browser.GetAsync("/api/v1/admin/environment", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        response.Headers.WwwAuthenticate.ToString().ShouldContain(StepUp.Error);
        (await browser.GetFromJsonAsync<BffUserDto>("/bff/user", TestContext.Current.CancellationToken))!.IsAuthenticated.ShouldBeTrue();
    }

    // the OpenID Connect callback of a step-up signs in once more over the running session: the new tokens replace the old ones
    [Fact]
    public async Task A_second_sign_in_replaces_the_session_and_its_tokens()
    {
        var browser = await StartAsync(new StubTokenEndpoint(HttpStatusCode.OK, """{"access_token":"a","refresh_token":"r","expires_in":900}"""));

        (await browser.GetAsync("/test/signin?access=fresh-access", TestContext.Current.CancellationToken)).EnsureSuccessStatusCode();

        (await browser.GetStringAsync("/test/token", TestContext.Current.CancellationToken)).ShouldBe("t:fresh-access");
    }

    [Fact]
    public async Task Session_stays_when_the_api_answers()
    {
        var browser = await StartAsync(new StubTokenEndpoint(HttpStatusCode.OK, """{"access_token":"a","refresh_token":"r","expires_in":900}"""),
            new StubTokenEndpoint(HttpStatusCode.Forbidden, "{}"));

        await browser.GetAsync("/api/v1/identity/me", TestContext.Current.CancellationToken);

        (await browser.GetFromJsonAsync<BffUserDto>("/bff/user", TestContext.Current.CancellationToken))!.IsAuthenticated.ShouldBeTrue();
    }

    [Fact]
    public async Task Mcp_is_forwarded_with_the_clients_key_but_never_with_the_browser_session()
    {
        var api = new RecordingApi();
        var browser = await StartAsync(new StubTokenEndpoint(HttpStatusCode.OK, """{"access_token":"a","refresh_token":"r","expires_in":900}"""), api);

        using var keyed = new HttpRequestMessage(HttpMethod.Post, "/mcp") { Content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json") };
        keyed.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", "cwk_key");
        keyed.Headers.Add("Mcp-Protocol-Version", "2025-06-18");
        keyed.Headers.Add("X-Other", "dropped");
        await browser.SendAsync(keyed, TestContext.Current.CancellationToken);
        using var token = new HttpRequestMessage(HttpMethod.Post, "/mcp") { Content = new StringContent("{}") };
        token.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", "eyJ.some.jwt");
        var refused = await browser.SendAsync(token, TestContext.Current.CancellationToken);

        // the client's own access token goes along (OAuth clients such as ChatGPT), the session's never
        api.Authorizations.ShouldBe(["Bearer cwk_key", "Bearer eyJ.some.jwt"]);
        refused.Headers.WwwAuthenticate.ToString().ShouldBe("Bearer resource_metadata=\"http://localhost/.well-known/oauth-protected-resource/mcp\"");
        api.Headers[0].ShouldContain("mcp-protocol-version");
        api.Headers[0].ShouldContain("content-type");
        api.Headers.ShouldAllBe(h => !h.Contains("cookie") && !h.Contains("x-other") && !h.Contains("origin"));

        api.Authorizations.Count.ShouldBe(2);
        // the API's 401 for the session-less call does not end the session
        (await browser.GetFromJsonAsync<BffUserDto>("/bff/user", TestContext.Current.CancellationToken))!.IsAuthenticated.ShouldBeTrue();
    }

    // ChatGPT (2026-12-23): sign-in, consent and token worked, then the API's MCP server answered 400 because the app's address dropped the
    // Mcp-Method/Mcp-Name headers that the 2026-07-28 protocol requires; a real MCP client through the app's address proves the whole MCP leg
    [Fact]
    public async Task An_mcp_client_lists_and_calls_tools_through_the_apps_address()
    {
        var api = WebApplication.CreateBuilder();
        api.WebHost.UseTestServer();
        api.Services.AddMcpServer().WithHttpTransport(o => o.Stateless = true)
            .WithTools([ModelContextProtocol.Server.McpServerTool.Create((string text) => "echo:" + text, new() { Name = "echo" })]);
        await using var apiApp = api.Build();
        apiApp.MapMcp("/mcp");
        await apiApp.StartAsync(TestContext.Current.CancellationToken);
        await StartAsync(new StubTokenEndpoint(HttpStatusCode.OK, """{"access_token":"a","refresh_token":"r","expires_in":900}"""), apiApp.GetTestServer().CreateHandler());
        var server = _app!.GetTestServer();
        using var http = new HttpClient(server.CreateHandler()) { BaseAddress = server.BaseAddress };
        http.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", "eyJ.some.jwt");

        await using var client = await ModelContextProtocol.Client.McpClient.CreateAsync(new ModelContextProtocol.Client.HttpClientTransport(
            new ModelContextProtocol.Client.HttpClientTransportOptions { Endpoint = new Uri(server.BaseAddress, "/mcp"), TransportMode = ModelContextProtocol.Client.HttpTransportMode.StreamableHttp }, http),
            cancellationToken: TestContext.Current.CancellationToken);

        (await client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken)).Select(t => t.Name).ShouldBe(["echo"]);
        var called = await client.CallToolAsync("echo", new Dictionary<string, object?> { ["text"] = "hi" }, cancellationToken: TestContext.Current.CancellationToken);
        ((ModelContextProtocol.Protocol.TextContentBlock)called.Content.Single()).Text.ShouldBe("echo:hi");
    }

    // the developer portal's "as me" preview: the widgets' frame page comes through here (bff=1) without the session; its widgets then call the
    // forwarders with the cookie, so no token reaches a script
    [Fact]
    public async Task The_preview_frame_is_forwarded_without_the_session()
    {
        var api = new RecordingApi();
        var browser = await StartAsync(new StubTokenEndpoint(HttpStatusCode.OK, """{"access_token":"a","refresh_token":"r","expires_in":900}"""), api);

        using var request = Frame("/bff/widgets/frame?tag=cw-data-table&key=pk_x&bff=0&attrs=%7B%7D", "iframe", "same-origin");
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", "forged");
        await browser.SendAsync(request, TestContext.Current.CancellationToken);

        var forwarded = api.Uris.ShouldHaveSingleItem();
        forwarded.AbsolutePath.ShouldBe("/widgets/frame");
        var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(forwarded.Query);
        ((string?)query["tag"], (string?)query["bff"], (string?)query["attrs"]).ShouldBe(("cw-data-table", "1", "{}"));
        query.ContainsKey("key").ShouldBeFalse(); // as me, not with a key
        api.Authorizations.ShouldBe([null]);
        api.Headers[0].ShouldNotContain("cookie");
        // the API's 401 for the page does not end the session
        (await browser.GetFromJsonAsync<BffUserDto>("/bff/user", TestContext.Current.CancellationToken))!.IsAuthenticated.ShouldBeTrue();
    }

    // another site may not open the frame page top level, as a popup or in a frame of its own: its widgets would act with the session
    [Theory]
    [InlineData(null, null)]
    [InlineData("iframe", null)]
    [InlineData(null, "same-origin")]
    [InlineData("document", "same-origin")]
    [InlineData("iframe", "cross-site")]
    [InlineData("iframe", "same-site")]
    [InlineData("iframe", "none")]
    public async Task The_preview_frame_answers_only_a_frame_of_this_origin(string? destination, string? site)
    {
        var api = new RecordingApi();
        var browser = await StartAsync(new StubTokenEndpoint(HttpStatusCode.OK, """{"access_token":"a","refresh_token":"r","expires_in":900}"""), api);

        using var request = Frame("/bff/widgets/frame?tag=cw-data-table", destination, site);
        (await browser.SendAsync(request, TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        api.Uris.ShouldBeEmpty();
    }

    private static HttpRequestMessage Frame(string url, string? destination, string? site)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (destination is not null) request.Headers.Add("Sec-Fetch-Dest", destination);
        if (site is not null) request.Headers.Add("Sec-Fetch-Site", site);
        return request;
    }

    [Theory]
    [InlineData("/mcp", "/mcp", true)]
    [InlineData("/mcp/x", "/mcp/x?a=..", true)]
    [InlineData("/mcp/../api/v1/identity/me", "/mcp/../api/v1/identity/me", false)]
    [InlineData("/mcp/../api", "/mcp/%2e%2e/api", false)]
    [InlineData("/mcp/x/api", "/mcp/x%2fapi", false)]
    [InlineData("/mcp/./x", "/mcp/./x", false)]
    [InlineData(@"/mcp\x", "/mcp%5cx", false)]
    public void Mcp_paths_stay_inside_the_mcp_route(string path, string raw, bool plain)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        context.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpRequestFeature>()!.RawTarget = raw;

        McpForwarding.IsPlainPath(context).ShouldBe(plain);
    }

    private sealed class RecordingApi : HttpMessageHandler
    {
        public List<string?> Authorizations { get; } = [];

        public List<string[]> Headers { get; } = [];

        public List<Uri> Uris { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Uris.Add(request.RequestUri!);
            Authorizations.Add(request.Headers.Authorization?.ToString());
            Headers.Add([.. request.Headers.Concat(request.Content?.Headers ?? Enumerable.Empty<KeyValuePair<string, IEnumerable<string>>>()).Select(h => h.Key.ToLowerInvariant())]);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized));
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_app is not null)
        {
            await _app.DisposeAsync();
        }
    }

    private async Task<HttpClient> StartAsync(StubTokenEndpoint endpoint, HttpMessageHandler? api = null)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Coworkee:Bff:Authority"] = "https://auth.test",
            ["Coworkee:Bff:ClientId"] = "web",
            ["Coworkee:Bff:ApiAddress"] = "http://api.test",
            ["Coworkee:Bff:AuthorizationEndpoint"] = "https://auth.test/connect/authorize",
        });
        builder.AddCoworkeeBff();
        builder.Services.AddHttpClient(nameof(TokenRefresher)).ConfigurePrimaryHttpMessageHandler(() => endpoint);
        if (api is not null)
        {
            builder.Services.AddSingleton<Yarp.ReverseProxy.Forwarder.IForwarderHttpClientFactory>(new StubForwarderClients(api));
        }
        _app = builder.Build();
        _app.MapCoworkeeBff();
        _app.MapGet("/test/signin", async (HttpContext context, string? access) =>
        {
            var properties = new AuthenticationProperties();
            properties.StoreTokens(
            [
                new AuthenticationToken { Name = "access_token", Value = access ?? "old-access" },
                new AuthenticationToken { Name = "refresh_token", Value = "old-refresh" },
                // without an access token of its own the session has expired tokens: the next request refreshes them
                new AuthenticationToken { Name = "expires_at", Value = DateTimeOffset.UtcNow.AddMinutes(access is null ? -1 : 10).ToString("o", CultureInfo.InvariantCulture) },
            ]);
            await context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
                new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", Guid.CreateVersion7().ToString()), new Claim("name", "Ada"), new Claim("system_tenant", "false")], "test", "name", "role")), properties);
        });
        _app.MapGet("/test/token", async (HttpContext context) => "t:" + await context.GetTokenAsync("access_token"));
        await _app.StartAsync();

        var server = _app.GetTestServer();
        var browser = new HttpClient(new CookieContainerHandler { InnerHandler = server.CreateHandler() }) { BaseAddress = server.BaseAddress };
        (await browser.GetAsync("/test/signin", TestContext.Current.CancellationToken)).EnsureSuccessStatusCode();
        return browser;
    }

    private sealed class StubForwarderClients(HttpMessageHandler handler) : Yarp.ReverseProxy.Forwarder.IForwarderHttpClientFactory
    {
        public HttpMessageInvoker CreateClient(Yarp.ReverseProxy.Forwarder.ForwarderHttpClientContext context) => new(handler, disposeHandler: false);
    }

    private sealed class StubTokenEndpoint(HttpStatusCode status, string body, string? wwwAuthenticate = null) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            var response = new HttpResponseMessage(status) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };
            if (wwwAuthenticate is not null)
            {
                response.Headers.TryAddWithoutValidation("WWW-Authenticate", wwwAuthenticate);
            }

            return Task.FromResult(response);
        }
    }
}
