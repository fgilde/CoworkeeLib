using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Coworkee.Contracts.Captcha;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Settings;
using Coworkee.Contracts.Widgets;
using Coworkee.Testing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;

namespace Coworkee.Widgets.Server.Tests;

/// <summary>AllowWidgetAnonymous: CORS for any site unless only listed ones, rate limits per visitor and per site, IP ranges, the optional captcha.</summary>
public sealed class AnonymousEndpointTests(WidgetsApp fixture) : IAsyncLifetime
{
    private const string Any = "https://any.example";
    private const string Listed = "https://listed.example";

    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await fixture.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => fixture.As(_setup.AdminUserId, _setup.TenantId);

    private static Task<HttpContext> SendAsync(WebApplication app, string method, string path, string? origin = null, string? ip = null, Action<HttpContext>? setup = null) =>
        app.GetTestServer().SendAsync(c =>
        {
            c.Request.Method = method;
            var query = path.IndexOf('?');
            c.Request.Path = query < 0 ? path : path[..query];
            c.Request.QueryString = query < 0 ? QueryString.Empty : new QueryString(path[query..]);
            if (origin is not null)
            {
                c.Request.Headers.Origin = origin;
            }

            if (ip is not null)
            {
                c.Connection.RemoteIpAddress = IPAddress.Parse(ip);
            }

            setup?.Invoke(c);
        }, Ct);

    private static async Task SetAsync(HttpClient admin, Dictionary<string, string?> values) =>
        (await admin.PutAsJsonAsync("/api/v1/settings/global", new SetSettingsRequest(values), Ct)).EnsureSuccessStatusCode();

    private static async Task<HttpResponseMessage> GetAsync(HttpClient client, string path, string origin)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("Origin", origin);
        return await client.SendAsync(request, Ct);
    }

    private async Task UseWidgetCaptchaAsync()
    {
        var created = await Admin.PostAsJsonAsync("/api/v1/captcha/providers", new CaptchaProviderRequest("Widgets", CaptchaProviderType.Turnstile, "site-key", "secret-key-123"), Ct);
        created.EnsureSuccessStatusCode();
        await SetAsync(Admin, new() { [CaptchaSettings.Widgets] = (await created.Content.ReadFromJsonAsync<Guid>(Ct)).ToString() });
    }

    [Fact]
    public async Task Anonymous_endpoints_answer_any_origin_by_default()
    {
        var call = await SendAsync(fixture.App, "GET", "/test/anon", Any, "198.51.100.10");

        call.Response.StatusCode.ShouldBe(StatusCodes.Status200OK);
        call.Response.Headers.AccessControlAllowOrigin.ToString().ShouldBe(Any);
        call.Response.Headers.AccessControlAllowCredentials.ShouldBeEmpty();
    }

    [Fact]
    public async Task Only_listed_origins_closes_anonymous_use_for_others()
    {
        await SetAsync(Admin, new() { [WidgetSettingNames.OnlyListedOrigins] = "true", [WidgetSettingNames.Origins] = Listed });

        (await SendAsync(fixture.App, "GET", "/test/anon", Any)).Response.StatusCode.ShouldBe(StatusCodes.Status403Forbidden);
        (await SendAsync(fixture.App, "POST", "/test/anon", Any)).Response.StatusCode.ShouldBe(StatusCodes.Status403Forbidden);
        // sandboxed frames and files send "null": a foreign site too
        (await SendAsync(fixture.App, "GET", "/test/anon", "null")).Response.StatusCode.ShouldBe(StatusCodes.Status403Forbidden);
        var listed = await SendAsync(fixture.App, "GET", "/test/anon", Listed);
        listed.Response.StatusCode.ShouldBe(StatusCodes.Status200OK);
        listed.Response.Headers.AccessControlAllowOrigin.ToString().ShouldBe(Listed);
        // the request's own origin and calls without one (no browser) pass
        (await SendAsync(fixture.App, "GET", "/test/anon", "http://localhost")).Response.StatusCode.ShouldBe(StatusCodes.Status200OK);
        (await SendAsync(fixture.App, "GET", "/test/anon")).Response.StatusCode.ShouldBe(StatusCodes.Status200OK);

        await SetAsync(Admin, new() { [WidgetSettingNames.OnlyListedOrigins] = "false" });
        (await SendAsync(fixture.App, "GET", "/test/anon", Any)).Response.StatusCode.ShouldBe(StatusCodes.Status200OK);
    }

    [Fact]
    public async Task Anonymous_calls_are_limited_per_ip_and_per_origin()
    {
        await using var app = await fixture.StartAsync(new Dictionary<string, string?>
        {
            ["Coworkee:Widgets:Anonymous:PermitLimit"] = "2",
            ["Coworkee:Widgets:Anonymous:OriginPermitLimit"] = "3",
        });

        (await SendAsync(app, "GET", "/test/anon", ip: "192.0.2.1")).Response.StatusCode.ShouldBe(StatusCodes.Status200OK);
        (await SendAsync(app, "GET", "/test/anon", ip: "192.0.2.1")).Response.StatusCode.ShouldBe(StatusCodes.Status200OK);
        (await SendAsync(app, "GET", "/test/anon", ip: "192.0.2.1")).Response.StatusCode.ShouldBe(StatusCodes.Status429TooManyRequests);

        var statuses = new List<int>();
        foreach (var ip in new[] { "192.0.2.11", "192.0.2.12", "192.0.2.13", "192.0.2.14" })
        {
            statuses.Add((await SendAsync(app, "GET", "/test/anon", Any, ip)).Response.StatusCode);
        }

        statuses.ShouldBe([200, 200, 200, 429]);
    }

    [Fact]
    public async Task Configured_policies_win_over_the_anonymous_limits()
    {
        await using var app = await fixture.StartAsync(new Dictionary<string, string?>
        {
            ["Coworkee:Widgets:Anonymous:PermitLimit"] = "1",
            ["Coworkee:RateLimiting:Policies:widgets:PermitLimit"] = "3",
            ["Coworkee:RateLimiting:Policies:widgets:Partition"] = "IpAddress",
        });

        var statuses = new List<int>();
        for (var i = 0; i < 4; i++)
        {
            statuses.Add((await SendAsync(app, "GET", "/test/anon", ip: "192.0.2.21")).Response.StatusCode);
        }

        statuses.ShouldBe([200, 200, 200, 429]);
    }

    [Fact]
    public async Task The_apps_own_origins_pass_only_listed_and_count_per_client()
    {
        const string own = "https://api.example";
        await using var app = await fixture.StartAsync(new Dictionary<string, string?>
        {
            ["Coworkee:Widgets:PublicUrl"] = own,
            ["Coworkee:Widgets:Anonymous:OriginPermitLimit"] = "3",
        });
        await SetAsync(app.GetTestClient().AsUser(_setup.AdminUserId, _setup.TenantId), new() { [WidgetSettingNames.OnlyListedOrigins] = "true" });

        (await SendAsync(app, "GET", "/test/anon", Any, "192.0.2.30")).Response.StatusCode.ShouldBe(StatusCodes.Status403Forbidden);
        for (var i = 1; i <= 5; i++)
        {
            (await SendAsync(app, "GET", "/test/anon", own, $"192.0.2.{30 + i}")).Response.StatusCode.ShouldBe(StatusCodes.Status200OK, $"visitor {i}");
        }
    }

    [Fact]
    public async Task The_captcha_endpoint_names_the_site_key_or_nothing()
    {
        var none = await GetAsync(fixture.Anonymous(), "/api/v1/widgets/captcha", Any);
        none.StatusCode.ShouldBe(HttpStatusCode.OK);
        none.Headers.GetValues("Access-Control-Allow-Origin").ShouldBe([Any]);
        (await none.Content.ReadAsStringAsync(Ct)).ShouldBeOneOf("", "null");

        await UseWidgetCaptchaAsync();

        var chosen = await GetAsync(fixture.Anonymous(), "/api/v1/widgets/captcha", Any);
        chosen.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await chosen.Content.ReadAsStringAsync(Ct);
        body.ShouldNotContain("secret-key-123");
        JsonSerializer.Deserialize<WidgetCaptchaDto>(body, JsonSerializerOptions.Web)
            .ShouldBe(new WidgetCaptchaDto(CaptchaProviderType.Turnstile, "site-key", CaptchaSettings.WidgetAction, "https://challenges.cloudflare.com/turnstile/v0/api.js"));
    }

    [Fact]
    public async Task Boot_follows_the_anonymous_rules()
    {
        await SetAsync(Admin, new() { [WidgetSettingNames.OnlyListedOrigins] = "true", [WidgetSettingNames.Origins] = Listed });

        (await SendAsync(fixture.App, "GET", "/api/v1/widgets/boot?culture=en", "https://unlisted.example")).Response.StatusCode.ShouldBe(StatusCodes.Status403Forbidden);
        (await SendAsync(fixture.App, "GET", "/api/v1/widgets/boot?culture=en", Listed)).Response.StatusCode.ShouldBe(StatusCodes.Status200OK);
    }

    [Fact]
    public async Task Anonymous_ip_ranges_refuse_other_addresses_but_not_keys()
    {
        const string shop = "https://shop.example";
        await SetAsync(Admin, new() { [WidgetSettingNames.AllowedIpRanges] = "203.0.113.0/24" });

        (await SendAsync(fixture.App, "GET", "/test/anon", Any, "198.51.100.1")).Response.StatusCode.ShouldBe(StatusCodes.Status403Forbidden);
        (await SendAsync(fixture.App, "GET", "/test/anon", Any, "203.0.113.5")).Response.StatusCode.ShouldBe(StatusCodes.Status200OK);

        var scope = (await Admin.GetFromJsonAsync<PermissionGroupDto[]>("/api/v1/identity/api-keys/scopes?kind=Publishable", Ct))!.SelectMany(g => g.Permissions).First().Name;
        var created = await Admin.PostAsJsonAsync("/api/v1/identity/api-keys",
            new CreateApiKeyRequest("Shop", null, DateTimeOffset.UtcNow.AddDays(30), [scope], ApiKeyKind.Publishable, [shop]), Ct);
        created.EnsureSuccessStatusCode();
        var secret = (await created.Content.ReadFromJsonAsync<CreatedApiKeyDto>(Ct))!.Secret;

        (await SendAsync(fixture.App, "GET", "/test/anon", shop, "198.51.100.1", c => c.Request.Headers[ApiKeyDefaults.Header] = secret))
            .Response.StatusCode.ShouldBe(StatusCodes.Status200OK);
        // a wrong key is no key: anonymous rules apply
        (await SendAsync(fixture.App, "GET", "/test/anon", shop, "198.51.100.1", c => c.Request.Headers[ApiKeyDefaults.Header] = secret + "x"))
            .Response.StatusCode.ShouldBe(StatusCodes.Status403Forbidden);

        await SetAsync(Admin, new() { [WidgetSettingNames.AllowedIpRanges] = "" });
        (await SendAsync(fixture.App, "GET", "/test/anon", Any, "198.51.100.1")).Response.StatusCode.ShouldBe(StatusCodes.Status200OK);
    }

    [Fact]
    public async Task A_configured_widget_captcha_is_required_on_writes()
    {
        (await fixture.Anonymous().PostAsync("/test/anon", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        await UseWidgetCaptchaAsync();

        var missing = await fixture.Anonymous().PostAsync("/test/anon", null, Ct);
        missing.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await missing.Content.ReadAsStringAsync(Ct)).ShouldContain(CaptchaFailures.MissingToken);

        using var wrong = new HttpRequestMessage(HttpMethod.Post, "/test/anon");
        wrong.Headers.Add(WidgetCaptchaFilter.Header, "forged");
        var refused = await fixture.Anonymous().SendAsync(wrong, Ct);
        refused.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await refused.Content.ReadAsStringAsync(Ct)).ShouldContain(CaptchaFailures.Rejected);

        using var solved = new HttpRequestMessage(HttpMethod.Post, "/test/anon");
        solved.Headers.Add(WidgetCaptchaFilter.Header, CaptchaStub.GoodToken);
        (await fixture.Anonymous().SendAsync(solved, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await fixture.Anonymous().GetAsync("/test/anon", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_refused_site_never_reaches_the_captcha_provider()
    {
        await UseWidgetCaptchaAsync();
        await SetAsync(Admin, new() { [WidgetSettingNames.OnlyListedOrigins] = "true", [WidgetSettingNames.Origins] = Listed });
        var calls = fixture.CaptchaHttp.Calls;

        var refused = await SendAsync(fixture.App, "POST", "/test/anon", "https://unlisted.example", setup: c => c.Request.Headers[WidgetCaptchaFilter.Header] = CaptchaStub.GoodToken);

        refused.Response.StatusCode.ShouldBe(StatusCodes.Status403Forbidden);
        fixture.CaptchaHttp.Calls.ShouldBe(calls);
    }

    [Fact]
    public async Task A_caller_with_a_key_still_needs_the_captcha_token()
    {
        const string shop = "https://shop.example";
        await UseWidgetCaptchaAsync();
        var scope = (await Admin.GetFromJsonAsync<PermissionGroupDto[]>("/api/v1/identity/api-keys/scopes?kind=Publishable", Ct))!.SelectMany(g => g.Permissions).First().Name;
        var created = await Admin.PostAsJsonAsync("/api/v1/identity/api-keys",
            new CreateApiKeyRequest("Shop", null, DateTimeOffset.UtcNow.AddDays(30), [scope], ApiKeyKind.Publishable, [shop]), Ct);
        created.EnsureSuccessStatusCode();
        var secret = (await created.Content.ReadFromJsonAsync<CreatedApiKeyDto>(Ct))!.Secret;

        (await SendAsync(fixture.App, "POST", "/test/anon", shop, setup: c => c.Request.Headers[ApiKeyDefaults.Header] = secret))
            .Response.StatusCode.ShouldBe(StatusCodes.Status400BadRequest);
        (await SendAsync(fixture.App, "POST", "/test/anon", shop, setup: c =>
        {
            c.Request.Headers[ApiKeyDefaults.Header] = secret;
            c.Request.Headers[WidgetCaptchaFilter.Header] = CaptchaStub.GoodToken;
        })).Response.StatusCode.ShouldBe(StatusCodes.Status200OK);
    }

    [Fact]
    public async Task The_self_hosted_proof_of_work_gives_a_fresh_puzzle_and_takes_its_solution_once()
    {
        var created = await Admin.PostAsJsonAsync("/api/v1/captcha/providers",
            new CaptchaProviderRequest("Own", CaptchaProviderType.ProofOfWork, "", Difficulty: 2_000), Ct);
        created.EnsureSuccessStatusCode();
        await SetAsync(Admin, new() { [CaptchaSettings.Widgets] = (await created.Content.ReadFromJsonAsync<Guid>(Ct)).ToString() });

        async Task<WidgetCaptchaDto> ChallengeAsync()
        {
            var response = await GetAsync(fixture.Anonymous(), "/api/v1/widgets/captcha", Any);
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            response.Headers.CacheControl!.NoStore.ShouldBeTrue();
            return JsonSerializer.Deserialize<WidgetCaptchaDto>(await response.Content.ReadAsStringAsync(Ct), JsonSerializerOptions.Web)!;
        }

        async Task<HttpResponseMessage> PostAsync(string? token)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/test/anon");
            request.Headers.Add("Origin", Any);
            if (token is not null)
            {
                request.Headers.Add(WidgetCaptchaFilter.Header, token);
            }

            return await fixture.Anonymous().SendAsync(request, Ct);
        }

        var calls = fixture.CaptchaHttp.Calls;
        var dto = await ChallengeAsync();
        dto.Type.ShouldBe(CaptchaProviderType.ProofOfWork);
        (dto.SiteKey, dto.ScriptUrl, dto.Action).ShouldBe(("", "", CaptchaSettings.WidgetAction));
        dto.ProofOfWork!.MaxNumber.ShouldBe(2_000);
        dto.ProofOfWork.Salt.ShouldEndWith("&action=widget&");
        (await ChallengeAsync()).ProofOfWork!.Challenge.ShouldNotBe(dto.ProofOfWork.Challenge);
        var token = ProofOfWorkSolver.Solve(dto.ProofOfWork);

        (await PostAsync(null)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await PostAsync(ProofOfWorkSolver.Token(dto.ProofOfWork, ProofOfWorkSolver.Find(dto.ProofOfWork) + 1))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await PostAsync(token)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var replayed = await PostAsync(token);
        replayed.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await replayed.Content.ReadAsStringAsync(Ct)).ShouldContain($"\"failure\":\"{CaptchaFailures.Rejected}\"");
        fixture.CaptchaHttp.Calls.ShouldBe(calls);
    }

    [Fact]
    public async Task A_widget_captcha_choice_that_cannot_be_read_refuses_writes()
    {
        await SetAsync(Admin, new() { [CaptchaSettings.Widgets] = Guid.NewGuid().ToString() }); // a configuration that does not exist

        var refused = await fixture.Anonymous().PostAsync("/test/anon", null, Ct);

        refused.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await refused.Content.ReadAsStringAsync(Ct)).ShouldContain($"\"failure\":\"{CaptchaFailures.Unavailable}\"");
    }
}
