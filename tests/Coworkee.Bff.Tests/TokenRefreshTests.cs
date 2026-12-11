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

    // the web component page's signed-in preview: the session's short-lived access token for the widgets frame, read by the app's own script only
    [Fact]
    public async Task Preview_token_needs_the_csrf_header_and_a_session()
    {
        var ct = TestContext.Current.CancellationToken;
        var browser = await StartAsync(new StubTokenEndpoint(HttpStatusCode.OK, """{"access_token":"new-access","refresh_token":"new-refresh","expires_in":900}"""));

        (await browser.GetAsync("/bff/token", ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest); // a plain navigation or a foreign form

        var response = await Token(browser);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
        var token = (await response.Content.ReadFromJsonAsync<BffTokenDto>(ct))!;
        (token.AccessToken, token.Name).ShouldBe(("new-access", "Ada")); // renewed first: the stored one had expired
        token.ExpiresIn.ShouldBeInRange(850, 900);
        (await response.Content.ReadAsStringAsync(ct)).ShouldNotContain("refresh"); // the refresh token stays on the server

        using var logout = new HttpRequestMessage(HttpMethod.Post, "/bff/logout");
        logout.Headers.Add("X-CSRF", "1");
        await browser.SendAsync(logout, ct);
        (await Token(browser)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        static Task<HttpResponseMessage> Token(HttpClient browser)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, "/bff/token");
            request.Headers.Add("X-CSRF", "1");
            return browser.SendAsync(request, TestContext.Current.CancellationToken);
        }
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
        await browser.SendAsync(token, TestContext.Current.CancellationToken);

        api.Authorizations.ShouldBe(["Bearer cwk_key", null]);
        api.Headers[0].ShouldContain("mcp-protocol-version");
        api.Headers[0].ShouldContain("content-type");
        api.Headers.ShouldAllBe(h => !h.Contains("cookie") && !h.Contains("x-other") && !h.Contains("origin"));

        api.Authorizations.Count.ShouldBe(2);
        // the API's 401 for the session-less call does not end the session
        (await browser.GetFromJsonAsync<BffUserDto>("/bff/user", TestContext.Current.CancellationToken))!.IsAuthenticated.ShouldBeTrue();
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

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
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
        _app.MapGet("/test/signin", async (HttpContext context) =>
        {
            var properties = new AuthenticationProperties();
            properties.StoreTokens(
            [
                new AuthenticationToken { Name = "access_token", Value = "old-access" },
                new AuthenticationToken { Name = "refresh_token", Value = "old-refresh" },
                new AuthenticationToken { Name = "expires_at", Value = DateTimeOffset.UtcNow.AddMinutes(-1).ToString("o", CultureInfo.InvariantCulture) },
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

    private sealed class StubTokenEndpoint(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") });
        }
    }
}
