using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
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
using Yarp.ReverseProxy.Forwarder;

namespace Coworkee.Bff.Tests;

/// <summary>
/// The API decides who may read its docs; the BFF sends a visitor it refuses for want of a sign-in through the login, forwards public docs without
/// any session and lets a request with its own API key act as that key alone.
/// </summary>
public sealed class ApiDocsForwardingTests : IAsyncDisposable
{
    private WebApplication? _app;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("/api-docs")]
    [InlineData("/swagger/index.html")]
    [InlineData("/scalar/")]
    [InlineData("/redoc/index.html?x=1")]
    public async Task A_visitor_the_docs_refuse_for_want_of_a_sign_in_signs_in_and_comes_back(string path)
    {
        var browser = await StartAsync(new DocsApi(publicDocs: false), signedIn: false);

        var response = await browser.GetAsync(path, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        response.Headers.Location!.Host.ShouldBe("auth.test");
        var state = System.Web.HttpUtility.ParseQueryString(response.Headers.Location.Query)["state"]!;
        var properties = _app!.Services.GetRequiredService<Microsoft.Extensions.Options.IOptionsMonitor<Microsoft.AspNetCore.Authentication.OpenIdConnect.OpenIdConnectOptions>>()
            .Get("OpenIdConnect").StateDataFormat.Unprotect(state)!;
        properties.RedirectUri.ShouldBe(path);
    }

    [Fact]
    public async Task The_client_question_and_the_openapi_document_get_plain_answers()
    {
        var browser = await StartAsync(new DocsApi(publicDocs: false), signedIn: false);

        (await browser.GetAsync("/api/v1/api-docs", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await browser.GetAsync("/openapi/v1.json", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Under_a_path_base_the_document_learns_it_so_the_reference_uis_call_the_api_there()
    {
        // the API names X-Forwarded-Prefix as the document's server (ApiDocs): Swagger UI's try-it went to the origin without /app
        var api = new DocsApi(publicDocs: true);
        var browser = await StartAsync(api, signedIn: false, pathBase: "/app");

        (await browser.GetAsync("/app/openapi/v1.json", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await browser.GetAsync("/openapi/v1.json", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        api.ForwardedPrefixes.ShouldBe(["/app", null]);
    }

    [Theory]
    [InlineData("/scalar/")]
    [InlineData("/redoc/index.html")]
    [InlineData("/swagger/index.html")]
    public async Task Public_docs_reach_visitors_without_a_sign_in_and_carry_no_session(string path)
    {
        var api = new DocsApi(publicDocs: true);
        var browser = await StartAsync(api, signedIn: false);

        (await browser.GetAsync(path, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        api.Authorizations.ShouldBe([null]);
    }

    [Fact]
    public async Task A_signed_in_reader_is_forwarded_with_his_session()
    {
        var api = new DocsApi(publicDocs: false);
        var browser = await StartAsync(api, signedIn: true);

        (await browser.GetAsync("/scalar/", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        api.Authorizations.ShouldBe(["Bearer session-token"]);
    }

    [Theory]
    [InlineData("/api-docs")]
    [InlineData("/api-docs?reference")]
    public async Task A_hard_load_of_the_api_docs_entry_reaches_the_api_before_the_client_pages(string path)
    {
        var api = new DocsApi(publicDocs: false);
        // the web host's Blazor pages answer every other address (CoworkeePageHost is "/{*Path}"), a bookmark of /api-docs among them if it lost
        var browser = await StartAsync(api, signedIn: true, app => app.MapGet("/{*path}", () => "client page"));

        (await browser.GetStringAsync(path, Ct)).ShouldBe("docs");

        api.Requests.ShouldBe([path]);
    }

    [Fact]
    public async Task A_request_with_its_own_api_key_acts_as_that_key_and_its_refusal_keeps_the_session()
    {
        var api = new DocsApi(publicDocs: true);
        var browser = await StartAsync(api, signedIn: true);

        using var keyed = new HttpRequestMessage(HttpMethod.Post, "/api/v1/things") { Content = new StringContent("{}") };
        keyed.Headers.Add(ApiKeyDefaults.Header, "cwk_wrong");
        (await browser.SendAsync(keyed, Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        using var bearer = new HttpRequestMessage(HttpMethod.Get, "/api/v1/things");
        bearer.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "cwk_key");
        await browser.SendAsync(bearer, Ct);

        api.Authorizations.ShouldBe([null, "Bearer cwk_key"]);
        (await browser.GetFromJsonAsync<BffUserDto>("/bff/user", Ct))!.IsAuthenticated.ShouldBeTrue();
    }

    // an API key is no cookie a foreign page could make the browser send: its calls need no CSRF header, the session's still do
    [Fact]
    public async Task An_api_key_call_needs_no_csrf_header_while_a_session_call_still_does()
    {
        var api = new DocsApi(publicDocs: true);
        var browser = await StartAsync(api, signedIn: true);

        using var keyed = new HttpRequestMessage(HttpMethod.Post, "/api/v1/things") { Content = new StringContent("{}") };
        keyed.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "cwk_key");
        (await browser.SendAsync(keyed, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        using var session = new HttpRequestMessage(HttpMethod.Post, "/api/v1/things") { Content = new StringContent("{}") };
        (await browser.SendAsync(session, Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        // the logout is the session's: a key does not lift its rule
        using var logout = new HttpRequestMessage(HttpMethod.Post, "/bff/logout");
        logout.Headers.Add(ApiKeyDefaults.Header, "cwk_key");
        (await browser.SendAsync(logout, Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        api.Authorizations.ShouldBe(["Bearer cwk_key"]);
    }

    // every forwarder of the API sends the session's token along: none of them lets a cookie alone change something
    [Theory]
    [InlineData("POST", "/odata/Things")]
    [InlineData("PATCH", "/odata/Things(1)")]
    [InlineData("DELETE", "/odata/Things(1)")]
    [InlineData("POST", "/openapi/v1.json")]
    [InlineData("POST", "/scalar/")]
    [InlineData("PUT", "/swagger/index.html")]
    public async Task Unsafe_session_requests_through_any_api_forwarder_need_the_csrf_header(string method, string path)
    {
        var api = new DocsApi(publicDocs: true);
        var browser = await StartAsync(api, signedIn: true);

        using var session = new HttpRequestMessage(new HttpMethod(method), path) { Content = new StringContent("{}") };
        (await browser.SendAsync(session, Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var withHeader = new HttpRequestMessage(new HttpMethod(method), path) { Content = new StringContent("{}") };
        withHeader.Headers.Add("X-CSRF", "1");
        (await browser.SendAsync(withHeader, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        using var keyed = new HttpRequestMessage(new HttpMethod(method), path) { Content = new StringContent("{}") };
        keyed.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "cwk_key");
        (await browser.SendAsync(keyed, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    public async ValueTask DisposeAsync()
    {
        if (_app is not null)
        {
            await _app.DisposeAsync();
        }
    }

    private async Task<HttpClient> StartAsync(DocsApi api, bool signedIn, Action<WebApplication>? map = null, string? pathBase = null)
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
        builder.Services.AddSingleton<IForwarderHttpClientFactory>(new StubClients(api));
        _app = builder.Build();
        if (pathBase is not null)
        {
            _app.UsePathBase(pathBase);
        }

        _app.MapCoworkeeBff();
        map?.Invoke(_app);
        _app.MapGet("/test/signin", async (HttpContext context) =>
        {
            var properties = new AuthenticationProperties();
            properties.StoreTokens(
            [
                new AuthenticationToken { Name = "access_token", Value = "session-token" },
                new AuthenticationToken { Name = "refresh_token", Value = "refresh" },
                new AuthenticationToken { Name = "expires_at", Value = DateTimeOffset.UtcNow.AddHours(1).ToString("o", CultureInfo.InvariantCulture) },
            ]);
            await context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
                new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", Guid.CreateVersion7().ToString()), new Claim("name", "Ada")], "test", "name", "role")), properties);
        });
        await _app.StartAsync(Ct);

        var server = _app.GetTestServer();
        var browser = new HttpClient(new CookieContainerHandler { InnerHandler = server.CreateHandler() }) { BaseAddress = server.BaseAddress };
        if (signedIn)
        {
            (await browser.GetAsync("/test/signin", Ct)).EnsureSuccessStatusCode();
        }

        return browser;
    }

    /// <summary>The API's rule: public docs for everyone, else only with a token; an API key it does not know is refused.</summary>
    private sealed class DocsApi(bool publicDocs) : HttpMessageHandler
    {
        public List<string?> Authorizations { get; } = [];

        public List<string> Requests { get; } = [];

        public List<string?> ForwardedPrefixes { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.AbsolutePath.StartsWith("/openapi/", StringComparison.Ordinal))
            {
                ForwardedPrefixes.Add(request.Headers.TryGetValues("X-Forwarded-Prefix", out var prefix) ? string.Join(",", prefix) : null);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
            }

            var authorization = request.Headers.Authorization?.ToString();
            Authorizations.Add(authorization);
            Requests.Add(request.RequestUri.PathAndQuery);
            var allowed = !request.Headers.Contains(ApiKeyDefaults.Header) && (publicDocs || authorization is not null);
            return Task.FromResult(new HttpResponseMessage(allowed ? HttpStatusCode.OK : HttpStatusCode.Unauthorized) { Content = new StringContent(allowed ? "docs" : "") });
        }
    }

    private sealed class StubClients(HttpMessageHandler handler) : IForwarderHttpClientFactory
    {
        public HttpMessageInvoker CreateClient(ForwarderHttpClientContext context) => new(handler, disposeHandler: false);
    }
}
