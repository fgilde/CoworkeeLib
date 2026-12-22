using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.WebUtilities;

namespace Coworkee.AuthServer.Tests;

public sealed partial class AuthorizationCodeFlowTests(AuthApp app) : IAsyncLifetime
{
    private Coworkee.Contracts.Identity.SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Discovery_document_is_published()
    {
        var discovery = await app.Browser().GetStringAsync("/.well-known/openid-configuration", Ct);

        discovery.ShouldContain("/connect/authorize");
        discovery.ShouldContain("/connect/token");
    }

    [Fact]
    public async Task Discovery_names_the_sign_in_page_by_the_issuer_and_what_servers_call_by_the_address_they_asked()
    {
        // a tool in a container asks by its own name for the auth server, the browser it sends there only knows the issuer
        using var request = new HttpRequestMessage(HttpMethod.Get, "/.well-known/openid-configuration");
        request.Headers.Host = "auth.dev.internal:7302";
        using var response = await app.Browser().SendAsync(request, Ct);
        using var discovery = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        var root = discovery.RootElement;

        root.GetProperty("issuer").GetString().ShouldBe("http://localhost/");
        root.GetProperty("authorization_endpoint").GetString().ShouldBe("http://localhost/connect/authorize");
        root.GetProperty("end_session_endpoint").GetString().ShouldBe("http://localhost/connect/endsession");
        root.GetProperty("token_endpoint").GetString().ShouldBe("http://auth.dev.internal:7302/connect/token");
        root.GetProperty("jwks_uri").GetString().ShouldStartWith("http://auth.dev.internal:7302/");
    }

    // OAuth clients of MCP servers (ChatGPT, Claude) ask for the authorization server metadata of RFC 8414 before OpenID Connect discovery
    [Fact]
    public async Task Authorization_server_metadata_is_published()
    {
        using var metadata = JsonDocument.Parse(await app.Browser().GetStringAsync("/.well-known/oauth-authorization-server", Ct));
        var root = metadata.RootElement;

        root.GetProperty("issuer").GetString().ShouldBe("http://localhost/");
        root.GetProperty("authorization_endpoint").GetString().ShouldBe("http://localhost/connect/authorize");
        root.GetProperty("token_endpoint").GetString().ShouldBe("http://localhost/connect/token");
        root.GetProperty("code_challenge_methods_supported").EnumerateArray().Select(m => m.GetString()).ShouldBe(["S256"]);
    }

    // the resource (RFC 8707) is the MCP server's address; the token's audience still comes from the scopes
    [Fact]
    public async Task Code_flow_takes_the_resource_of_an_mcp_client()
    {
        var flow = new OidcFlow(app) { Extra = { ["resource"] = "https://app.test/mcp" } };

        var tokens = await flow.SignInAsync("admin@acme.test", "Admin#12345");

        var access = new JwtSecurityTokenHandler().ReadJwtToken(tokens.GetProperty("access_token").GetString());
        access.Audiences.ShouldContain("test_api");
        access.Audiences.ShouldNotContain("https://app.test/mcp");
        (await flow.RefreshAsync(tokens)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Anonymous_authorize_redirects_to_login()
    {
        var browser = NoRedirects();
        var response = await browser.GetAsync(AuthorizeUrl(Challenge(Verifier())), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        response.Headers.Location!.ToString().ShouldContain("/Account/Login");
    }

    [Fact]
    public async Task Code_flow_issues_tokens_with_user_and_tenant_claims()
    {
        var tokens = await SignInAsync("admin@acme.test", "Admin#12345");

        var access = new JwtSecurityTokenHandler().ReadJwtToken(tokens.GetProperty("access_token").GetString());
        access.Claims.Single(c => c.Type == "sub").Value.ShouldBe(_setup.AdminUserId.ToString());
        access.Claims.Single(c => c.Type == "tenant").Value.ShouldBe(_setup.TenantId.ToString());
        access.Audiences.ShouldContain("test_api");
        tokens.TryGetProperty("refresh_token", out _).ShouldBeTrue();
    }

    [Fact]
    public async Task User_info_names_the_user_of_the_access_token_with_its_roles_as_a_list()
    {
        var tokens = await SignInAsync("admin@acme.test", "Admin#12345");
        using var request = new HttpRequestMessage(HttpMethod.Get, "/connect/userinfo");
        request.Headers.Authorization = new("Bearer", tokens.GetProperty("access_token").GetString());

        using var response = await app.Browser().SendAsync(request, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var info = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));

        info.RootElement.GetProperty("sub").GetString().ShouldBe(_setup.AdminUserId.ToString());
        info.RootElement.GetProperty("email").GetString().ShouldBe("admin@acme.test");
        info.RootElement.GetProperty("role").ValueKind.ShouldBe(JsonValueKind.Array);
        (await app.Browser().GetAsync("/connect/userinfo", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Token_storage_is_not_written_to_the_audit_log()
    {
        await SignInAsync("admin@acme.test", "Admin#12345");

        (await app.AuditEntriesForAsync("OpenIddict")).ShouldBe(0);
    }

    [Fact]
    public async Task Refresh_issues_new_tokens()
    {
        var tokens = await SignInAsync("admin@acme.test", "Admin#12345");

        var refreshed = await RefreshAsync(tokens.GetProperty("refresh_token").GetString()!);

        refreshed.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Deactivated_user_cannot_refresh()
    {
        var tokens = await SignInAsync("admin@acme.test", "Admin#12345");
        await app.DeactivateAsync(_setup.AdminUserId);

        var refreshed = await RefreshAsync(tokens.GetProperty("refresh_token").GetString()!);

        refreshed.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await refreshed.Content.ReadAsStringAsync(Ct)).ShouldContain("invalid_grant");
    }

    [Fact]
    public async Task Deactivated_user_cannot_sign_in()
    {
        await app.DeactivateAsync(_setup.AdminUserId);

        var (response, _) = await PostLoginAsync(NoRedirects(), "admin@acme.test", "Admin#12345", "/");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Wrong_password_stays_on_login_page()
    {
        var (response, _) = await PostLoginAsync(NoRedirects(), "admin@acme.test", "wrong-password", "/");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Repeated_wrong_passwords_lock_the_account()
    {
        for (var attempt = 0; attempt < 10; attempt++)
        {
            await PostLoginAsync(NoRedirects(), "admin@acme.test", "wrong-password", "/");
        }

        var (response, html) = await PostLoginAsync(NoRedirects(), "admin@acme.test", "Admin#12345", "/");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        html.ShouldContain("Too many attempts");
    }

    [Fact]
    public async Task Unknown_redirect_uri_is_rejected()
    {
        var url = AuthorizeUrl(Challenge(Verifier())).Replace(Uri.EscapeDataString(AuthApp.RedirectUri), Uri.EscapeDataString("https://evil.test/cb"), StringComparison.Ordinal);

        var response = await NoRedirects().GetAsync(url, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Missing_pkce_is_rejected()
    {
        var url = QueryHelpers.AddQueryString("/connect/authorize", new Dictionary<string, string?>
        {
            ["client_id"] = AuthApp.ClientId,
            ["response_type"] = "code",
            ["redirect_uri"] = AuthApp.RedirectUri,
            ["scope"] = "openid profile",
            ["state"] = "s",
        });

        var response = await NoRedirects().GetAsync(url, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Form_post_answer_may_run_its_submit_script()
    {
        var browser = NoRedirects();
        var authorize = await browser.GetAsync(AuthorizeUrl(Challenge(Verifier())) + "&response_mode=form_post", Ct);
        var returnUrl = QueryHelpers.ParseQuery(new Uri(new Uri("http://localhost"), authorize.Headers.Location!.ToString()).Query)["ReturnUrl"].ToString();
        var (login, _) = await PostLoginAsync(browser, "admin@acme.test", "Admin#12345", returnUrl);

        var answer = await browser.GetAsync(login.Headers.Location, Ct);
        var html = await answer.Content.ReadAsStringAsync(Ct);
        html.ShouldContain("name=\"code\"");
        var script = Regex.Match(html, "<script>(.*?)</script>", RegexOptions.Singleline).Groups[1].Value;
        var hash = $"'sha256-{Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(script)))}'";
        string.Join(' ', answer.Headers.GetValues("Content-Security-Policy")).ShouldContain($"script-src 'self' {hash}");
    }

    private HttpClient NoRedirects() => app.Browser();

    private async Task<JsonElement> SignInAsync(string email, string password)
    {
        var browser = NoRedirects();
        var verifier = Verifier();
        var authorize = await browser.GetAsync(AuthorizeUrl(Challenge(verifier)), Ct);
        var loginUrl = authorize.Headers.Location!.ToString();
        var returnUrl = QueryHelpers.ParseQuery(new Uri(new Uri("http://localhost"), loginUrl).Query)["ReturnUrl"].ToString();

        var (login, _) = await PostLoginAsync(browser, email, password, returnUrl);
        login.StatusCode.ShouldBe(HttpStatusCode.Redirect);

        var callback = await browser.GetAsync(login.Headers.Location, Ct);
        var code = QueryHelpers.ParseQuery(callback.Headers.Location!.Query)["code"].ToString();
        code.ShouldNotBeNullOrEmpty();

        var token = await browser.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = AuthApp.RedirectUri,
            ["client_id"] = AuthApp.ClientId,
            ["code_verifier"] = verifier,
        }), Ct);
        token.StatusCode.ShouldBe(HttpStatusCode.OK);
        return JsonDocument.Parse(await token.Content.ReadAsStringAsync(Ct)).RootElement;
    }

    private Task<HttpResponseMessage> RefreshAsync(string refreshToken) =>
        NoRedirects().PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = refreshToken,
            ["client_id"] = AuthApp.ClientId,
        }), Ct);

    private static async Task<(HttpResponseMessage Response, string Html)> PostLoginAsync(HttpClient browser, string email, string password, string returnUrl)
    {
        var page = await browser.GetStringAsync("/Account/Login?ReturnUrl=" + Uri.EscapeDataString(returnUrl), Ct);
        var antiforgery = AntiforgeryToken().Match(page).Groups[1].Value;
        var response = await browser.PostAsync("/Account/Login?ReturnUrl=" + Uri.EscapeDataString(returnUrl), new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Input.Email"] = email,
            ["Input.Password"] = password,
            ["__RequestVerificationToken"] = antiforgery,
        }), Ct);
        return (response, await response.Content.ReadAsStringAsync(Ct));
    }

    private static string AuthorizeUrl(string challenge) => QueryHelpers.AddQueryString("/connect/authorize", new Dictionary<string, string?>
    {
        ["client_id"] = AuthApp.ClientId,
        ["response_type"] = "code",
        ["redirect_uri"] = AuthApp.RedirectUri,
        ["scope"] = "openid profile email roles offline_access test_api",
        ["code_challenge"] = challenge,
        ["code_challenge_method"] = "S256",
        ["state"] = "state",
    });

    private static string Verifier() => Base64Url(RandomNumberGenerator.GetBytes(32));

    private static string Challenge(string verifier) => Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex AntiforgeryToken();
}
