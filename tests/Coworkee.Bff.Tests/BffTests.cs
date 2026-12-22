using Coworkee.Contracts.Configuration;
using System.Net;
using System.Net.Http.Json;
using Coworkee.Contracts.Identity;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Bff.Tests;

public sealed class BffTests : IAsyncLifetime
{
    private static readonly Guid Impersonator = Guid.CreateVersion7();
    private WebApplication _app = null!;
    private HttpClient _client = null!;

    public async ValueTask InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Coworkee:Bff:Authority"] = "https://auth.test",
            ["Coworkee:Bff:ClientId"] = "web",
            ["Coworkee:Bff:ApiAddress"] = "http://api.test",
            ["Coworkee:Bff:AuthorizationEndpoint"] = "https://auth.test/connect/authorize",
            ["Coworkee:Bff:ForwardedPrefixes:0"] = "/admin/jobs",
            ["Coworkee:Bff:FrameAncestors:0"] = "https://desk.test/",
            ["Coworkee:Mcp:Path"] = "/ai/mcp",
            ["Coworkee:Bff:Scopes:0"] = "app_api",
            ["Coworkee:AirWorks:Launcher"] = "overlay",
        });
        builder.AddCoworkeeBff();
        _app = builder.Build();
        _app.MapCoworkeeBff();
        _app.MapGet("/test/page", () => "page").RequireAuthorization("perm:Identity.Roles.View");
        _app.MapGet("/test/signin", (HttpContext context) => context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("sub", Guid.CreateVersion7().ToString()), new Claim("name", "Bob"), new Claim(ImpersonationClaims.Impersonator, Impersonator.ToString()),
             new Claim(ImpersonationClaims.ImpersonatorName, "Ada Admin"), new Claim("sid", "session-1")], "test", "name", "role"))));
        await _app.StartAsync();
        _client = _app.GetTestClient();
    }

    public async ValueTask DisposeAsync() => await _app.DisposeAsync();

    [Fact]
    public async Task Pages_may_be_framed_by_the_configured_origins_only()
    {
        var response = await _client.GetAsync("/bff/user", TestContext.Current.CancellationToken);

        response.Headers.GetValues("Content-Security-Policy").ShouldContain("frame-ancestors 'self' https://desk.test");
    }

    [Fact]
    public async Task Anonymous_user_endpoint_reports_signed_out()
    {
        var user = await _client.GetFromJsonAsync<BffUserDto>("/bff/user", TestContext.Current.CancellationToken);

        user!.IsAuthenticated.ShouldBeFalse();
        user.Launcher.ShouldBe("overlay");
    }

    [Fact]
    public async Task Unsafe_api_call_without_csrf_header_is_rejected() =>
        (await _client.PostAsync("/api/v1/identity/users", new StringContent("{}"), TestContext.Current.CancellationToken))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);

    [Fact]
    public async Task Unsafe_api_call_with_csrf_header_is_forwarded()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/identity/users") { Content = new StringContent("{}") };
        request.Headers.Add("X-CSRF", "1");

        (await _client.SendAsync(request, TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.BadGateway);
    }

    [Fact]
    public async Task Unsubscribe_form_post_is_forwarded_without_csrf_header() =>
        (await _client.PostAsync("/api/v1/mail/unsubscribe", new FormUrlEncodedContent([new("token", "x")]), TestContext.Current.CancellationToken))
            .StatusCode.ShouldBe(HttpStatusCode.BadGateway);

    // also for a visitor who is not signed in, e.g. the public CMS pages and the footer
    [Theory]
    [InlineData("/api/v1/system")]
    [InlineData("/api/v1/cms/pages/visible")]
    [InlineData("/api/v1/cms/pages/by-slug/help/getting-started")]
    public async Task Safe_api_call_is_forwarded_without_csrf_header(string path) =>
        (await _client.GetAsync(path, TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.BadGateway);

    [Fact]
    public async Task Mcp_is_forwarded_under_the_configured_path_only()
    {
        (await _client.PostAsync("/ai/mcp", new StringContent("{}"), TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.BadGateway);
        (await _client.PostAsync("/mcp", new StringContent("{}"), TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    // OAuth clients given the app's MCP address find the auth server here, under the app's address
    [Theory]
    [InlineData("/.well-known/oauth-protected-resource/ai/mcp")]
    [InlineData("/.well-known/oauth-protected-resource")]
    public async Task Mcp_resource_metadata_names_the_auth_server(string path)
    {
        var metadata = (await _client.GetFromJsonAsync<System.Text.Json.Nodes.JsonObject>(path, TestContext.Current.CancellationToken))!;

        metadata["resource"]!.GetValue<string>().ShouldBe("http://localhost/ai/mcp");
        metadata["authorization_servers"]!.AsArray().Select(s => s!.GetValue<string>()).ShouldBe(["https://auth.test/"]);
        metadata["scopes_supported"]!.AsArray().Select(s => s!.GetValue<string>()).ShouldBe(["app_api", "offline_access"]);
        metadata["bearer_methods_supported"]!.AsArray().Select(s => s!.GetValue<string>()).ShouldBe(["header"]);
    }

    [Fact]
    public async Task Mcp_resource_metadata_names_the_configured_address_not_the_host_header_and_is_not_stored()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Coworkee:Bff:Authority"] = "https://auth.test",
            ["Coworkee:Bff:ClientId"] = "web",
            ["Coworkee:Bff:ApiAddress"] = "http://api.test",
            ["Coworkee:Bff:Scopes:0"] = "app_api",
            ["Coworkee:Mcp:Resource"] = "https://app.example/mcp",
        });
        builder.AddCoworkeeBff();
        await using var app = builder.Build();
        app.MapCoworkeeBff();
        await app.StartAsync(TestContext.Current.CancellationToken);
        var client = app.GetTestClient();
        var request = new HttpRequestMessage(HttpMethod.Get, "/.well-known/oauth-protected-resource/mcp");
        request.Headers.Host = "evil.test";

        var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        (await response.Content.ReadFromJsonAsync<System.Text.Json.Nodes.JsonObject>(TestContext.Current.CancellationToken))!["resource"]!.GetValue<string>()
            .ShouldBe("https://app.example/mcp");
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
        McpResourceAddress.Under("https://app.example/base/mcp", "/mcp", "/.well-known/oauth-protected-resource/mcp")
            .ShouldBe("https://app.example/base/.well-known/oauth-protected-resource/mcp");
        McpResourceAddress.Under("https://app.example/other", "/mcp", "/x").ShouldBeNull();
    }

    [Fact]
    public async Task Configured_prefixes_are_forwarded()
    {
        (await _client.GetAsync("/admin/jobs/recurring", TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.BadGateway);
        (await _client.GetAsync("/admin/other", TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Logout_without_csrf_header_is_rejected() =>
        (await _client.PostAsync("/bff/logout", null, TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

    [Theory]
    [InlineData("/\\evil.test")]
    [InlineData("/\t/evil.test")]
    [InlineData("//evil.test")]
    [InlineData("https://evil.test")]
    public async Task Login_never_redirects_off_site(string returnUrl)
    {
        var response = await _client.GetAsync("/bff/login?returnUrl=" + Uri.EscapeDataString(returnUrl), TestContext.Current.CancellationToken);

        var state = System.Web.HttpUtility.ParseQueryString(response.Headers.Location!.Query)["state"]!;
        var properties = _app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptionsMonitor<Microsoft.AspNetCore.Authentication.OpenIdConnect.OpenIdConnectOptions>>()
            .Get("OpenIdConnect").StateDataFormat.Unprotect(state)!;
        properties.RedirectUri.ShouldBe("/");
    }

    [Fact]
    public async Task The_user_names_who_signed_in_as_him_and_offers_no_account_pages()
    {
        var server = _app.GetTestServer();
        var browser = new HttpClient(new CookieContainerHandler { InnerHandler = server.CreateHandler() }) { BaseAddress = server.BaseAddress };
        (await browser.GetAsync("/test/signin", TestContext.Current.CancellationToken)).EnsureSuccessStatusCode();

        var user = await browser.GetFromJsonAsync<BffUserDto>("/bff/user", TestContext.Current.CancellationToken);

        (user!.Name, user.ImpersonatorId, user.ImpersonatorName, user.ManageUrl, user.SessionId).ShouldBe(("Bob", Impersonator, "Ada Admin", null, "session-1"));
    }

    [Fact]
    public async Task Log_in_as_and_back_go_through_the_auth_server_and_return_through_the_login()
    {
        var start = await _client.GetAsync("/bff/impersonate?ticket=t%2B1&returnUrl=%2Fadmin", TestContext.Current.CancellationToken);
        var stop = await _client.GetAsync("/bff/stop-impersonation", TestContext.Current.CancellationToken);

        start.Headers.Location!.ToString().ShouldBe("https://auth.test/Account/Impersonate?ticket=t%2B1&returnUrl=http%3A%2F%2Flocalhost%2Fbff%2Flogin%3FreturnUrl%3D%252Fadmin");
        stop.Headers.Location!.ToString().ShouldBe("https://auth.test/Account/StopImpersonation?returnUrl=http%3A%2F%2Flocalhost%2Fbff%2Flogin%3FreturnUrl%3D%252F");
        (await _client.GetAsync("/bff/impersonate?returnUrl=%2F", TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task The_sign_in_preview_frame_goes_to_the_auth_servers_preview_with_the_design()
    {
        var preview = await _client.GetAsync("/bff/sign-in-preview?design=" + Uri.EscapeDataString("{\"layout\":\"Card\"}"), TestContext.Current.CancellationToken);

        preview.Headers.Location!.OriginalString.ShouldBe("https://auth.test/Account/Preview?design=%7B%22layout%22%3A%22Card%22%7D");
        (await _client.GetAsync("/bff/sign-in-preview", TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await _client.GetAsync("/bff/sign-in-preview?page=register&mode=dark&design=" + Uri.EscapeDataString("{}"), TestContext.Current.CancellationToken))
            .Headers.Location!.OriginalString.ShouldBe("https://auth.test/Account/Preview/Register?design=%7B%7D&mode=dark");
    }

    [Fact]
    public async Task The_captcha_test_frame_goes_to_the_auth_servers_widget_page_with_its_query()
    {
        var test = await _client.GetAsync("/bff/captcha-test?type=Turnstile&siteKey=1x00000000000000000000AA&theme=dark", TestContext.Current.CancellationToken);

        test.Headers.Location!.OriginalString.ShouldBe("https://auth.test/Account/CaptchaTest?type=Turnstile&siteKey=1x00000000000000000000AA&theme=dark");
    }

    [Theory]
    [InlineData("/\\evil.test")]
    [InlineData("/\t/evil.test")]
    [InlineData("/a/..\\\\evil.test")]
    [InlineData("//evil.test")]
    [InlineData("https://evil.test")]
    public async Task Log_in_as_and_back_never_return_off_site(string returnUrl)
    {
        (await _client.GetAsync("/bff/impersonate?ticket=t&returnUrl=" + Uri.EscapeDataString(returnUrl), TestContext.Current.CancellationToken))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await _client.GetAsync("/bff/stop-impersonation?returnUrl=" + Uri.EscapeDataString(returnUrl), TestContext.Current.CancellationToken))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Pages_with_client_permission_policies_challenge_instead_of_failing() =>
        (await _client.GetAsync("/test/page", TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.Redirect);

    [Fact]
    public async Task Login_challenges_the_identity_provider()
    {
        var response = await _client.GetAsync("/bff/login?returnUrl=/admin", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Redirect);
    }

    [Fact]
    public void Session_cookie_keeps_the_default_name_unless_one_is_configured()
    {
        CookieName(_app.Services).ShouldBe(".AspNetCore.Cookies");

        var builder = WebApplication.CreateBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Coworkee:Bff:Authority"] = "https://auth.test",
            ["Coworkee:Bff:ClientId"] = "airworks",
            ["Coworkee:Bff:CookieName"] = "shop-airworks",
        });
        builder.AddCoworkeeBff();

        CookieName(builder.Build().Services).ShouldBe("shop-airworks");
    }

    private static string? CookieName(IServiceProvider services) =>
        services.GetRequiredService<Microsoft.Extensions.Options.IOptionsMonitor<Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationOptions>>().Get("Cookies").Cookie.Name;

    [Fact]
    public async Task Login_passes_the_login_hint_to_the_identity_provider()
    {
        var response = await _client.GetAsync("/bff/login?returnUrl=/admin&loginHint=" + Uri.EscapeDataString("ada@acme.test"), TestContext.Current.CancellationToken);

        response.Headers.Location!.Query.ShouldContain("login_hint=ada%40acme.test");
    }

    [Fact]
    public async Task Login_passes_a_fresh_sign_in_request_to_the_identity_provider()
    {
        var response = await _client.GetAsync("/bff/login?returnUrl=/admin/environment&prompt=login&max_age=0", TestContext.Current.CancellationToken);

        response.Headers.Location!.Query.ShouldContain("prompt=login");
        response.Headers.Location.Query.ShouldContain("max_age=0");
    }

    [Theory]
    [InlineData("prompt=none")]
    [InlineData("prompt=consent")]
    [InlineData("max_age=-1")]
    [InlineData("max_age=abc")]
    [InlineData("max_age=86401")]
    public async Task Login_drops_other_prompts_and_invalid_ages(string query)
    {
        var response = await _client.GetAsync("/bff/login?returnUrl=/admin&" + query, TestContext.Current.CancellationToken);

        response.Headers.Location!.Query.ShouldNotContain("prompt=");
        response.Headers.Location.Query.ShouldNotContain("max_age=");
    }

    [Fact]
    public async Task Login_names_the_theme_this_browser_used_last_so_the_sign_in_page_shows_its_design()
    {
        var theme = Guid.NewGuid();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/bff/login?returnUrl=/admin");
        request.Headers.Add("Cookie", $"{LoadingScreenPreferences.Cookie}=mode=dark&theme={theme}");

        var named = await _client.SendAsync(request, TestContext.Current.CancellationToken);
        var none = await _client.GetAsync("/bff/login?returnUrl=/admin", TestContext.Current.CancellationToken);

        named.Headers.Location!.Query.ShouldContain($"{Contracts.Theming.SignInDesign.ThemeParameter}={theme}");
        none.Headers.Location!.Query.ShouldNotContain(Contracts.Theming.SignInDesign.ThemeParameter);
    }
}
