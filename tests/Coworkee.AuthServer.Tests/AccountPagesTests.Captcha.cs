using System.Net;
using Coworkee.Account.Captcha;
using Coworkee.Contracts.Auditing;
using Coworkee.Contracts.Captcha;
using Coworkee.Contracts.Identity;
using Coworkee.Identity.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.AuthServer.Tests;

public sealed partial class AccountPagesTests
{
    private const string CaptchaRefused = "Complete the security check and try again.";
    private const string CaptchaUnavailable = "The security check is not available right now. Try again later.";

    // the providers with a script and keys; the self-hosted proof of work has its own tests (AccountPagesTests.ProofOfWork.cs)
    public static TheoryData<CaptchaProviderType> CaptchaTypes => [.. Enum.GetValues<CaptchaProviderType>().Where(t => CaptchaProviderInfo.For(t).NeedsKeys)];

    [Fact]
    public async Task Without_a_captcha_the_sign_in_shows_no_widget_and_the_policy_names_no_provider()
    {
        using var response = await app.Browser().GetAsync("/Account/Login", Ct);

        (await response.Content.ReadAsStringAsync(Ct)).ShouldNotContain("data-captcha");
        Captchas.ShouldNotNameAnyProvider(response.Headers.GetValues("Content-Security-Policy").Single());
    }

    [Theory]
    [MemberData(nameof(CaptchaTypes))]
    public async Task The_chosen_captcha_shows_on_the_sign_in_and_only_its_origins_enter_the_policy(CaptchaProviderType type)
    {
        await Captchas.UseAsync(app, _setup, CaptchaSettings.SignIn, type);
        var info = CaptchaProviderInfo.For(type);

        using var response = await app.Browser().GetAsync("/Account/Login", Ct);
        var html = await response.Content.ReadAsStringAsync(Ct);

        html.ShouldContain($"data-captcha=\"{type}\"");
        html.ShouldContain(WebUtility.HtmlEncode(info.ScriptFor(Captchas.SiteKey)));
        html.ShouldContain(info.WidgetClass is { } widget ? $"class=\"{widget}\" data-sitekey=\"{Captchas.SiteKey}\"" : $"name=\"{info.ResponseField}\" data-sitekey=\"{Captchas.SiteKey}\" data-action=\"login\"");
        html.ShouldNotContain(Captchas.Secret);
        var policy = response.Headers.GetValues("Content-Security-Policy").Single();
        policy.ShouldContain($"script-src 'self' {CoworkeeAuthServerModule.FormPostScriptHash} {string.Join(' ', info.ScriptSources)}");
        policy.ShouldContain($"frame-src 'self' {string.Join(' ', info.FrameSources)}");
        foreach (var origin in CaptchaProviderInfo.All.Where(i => i.Type != type).SelectMany(Captchas.Origins).Except(Captchas.Origins(info)))
        {
            policy.ShouldNotContain(origin);
        }
    }

    [Fact]
    public async Task A_missing_or_forged_captcha_token_is_refused_before_the_password_check_alike_for_unknown_users_and_logged()
    {
        await Captchas.UseAsync(app, _setup, CaptchaSettings.SignIn, CaptchaProviderType.Turnstile);

        var known = await PostFormAsync(app.Browser(), "/Account/Login", new() { ["Input.Email"] = "admin@acme.test", ["Input.Password"] = Password });
        var unknown = await PostFormAsync(app.Browser(), "/Account/Login", new() { ["Input.Email"] = "nobody@acme.test", ["Input.Password"] = Password });
        app.CaptchaHttp.Requests.ShouldBeEmpty();
        app.CaptchaHttp.Respond = () => CaptchaStub.Answer(new Dictionary<string, object> { ["success"] = false, ["error-codes"] = new[] { "invalid-input-response" } });
        var forged = await PostFormAsync(app.Browser(), "/Account/Login",
            new() { ["Input.Email"] = "admin@acme.test", ["Input.Password"] = Password, ["cf-turnstile-response"] = "forged" });

        foreach (var (response, html) in new[] { known, unknown, forged })
        {
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            html.ShouldContain(CaptchaRefused);
            html.ShouldContain("data-captcha=\"Turnstile\"");
        }

        app.CaptchaHttp.Requests.ShouldHaveSingleItem().Body.ShouldContain("response=forged");
        (await app.InDbAsync(db => db.Set<User>().SingleAsync(u => u.Id == _setup.AdminUserId, Ct))).AccessFailedCount.ShouldBe(0);
        var events = await SecurityEventsAsync();
        events.Select(e => (e.Succeeded, e.Reason, e.UserId)).ShouldBe([(false, SecurityReasons.CaptchaFailed, null), (false, SecurityReasons.CaptchaFailed, null), (false, SecurityReasons.CaptchaFailed, null)]);
        events[0].Details!.ShouldContain(CaptchaFailures.MissingToken);
        events[1].Details!.ShouldContain("nobody@acme.test");
        events[2].Details!.ShouldContain(CaptchaFailures.Rejected);
        events.ShouldAllBe(e => !e.Details!.Contains("forged"));
    }

    [Fact]
    public async Task A_solved_captcha_lets_the_password_sign_in()
    {
        await Captchas.UseAsync(app, _setup, CaptchaSettings.SignIn, CaptchaProviderType.HCaptcha);

        var (response, _) = await PostFormAsync(app.Browser(), "/Account/Login?ReturnUrl=%2F",
            new() { ["Input.Email"] = "admin@acme.test", ["Input.Password"] = Password, ["h-captcha-response"] = "solved" });

        response.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        var (url, body) = app.CaptchaHttp.Requests.ShouldHaveSingleItem();
        url.ShouldBe(new Uri("https://api.hcaptcha.com/siteverify"));
        body.ShouldContain("response=solved");
        (await SecurityEventsAsync()).ShouldHaveSingleItem().ShouldSatisfyAllConditions(e => e.Succeeded.ShouldBeTrue(), e => e.Reason.ShouldBeNull());
    }

    [Fact]
    public async Task A_provider_outage_refuses_the_sign_in_unless_fail_open_lets_it_pass_and_logs_that()
    {
        await Captchas.UseAsync(app, _setup, CaptchaSettings.SignIn, CaptchaProviderType.ReCaptchaV2);
        app.CaptchaHttp.Respond = () => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        var fields = () => new Dictionary<string, string> { ["Input.Email"] = "admin@acme.test", ["Input.Password"] = Password, ["g-recaptcha-response"] = "solved" };

        var (closed, html) = await PostFormAsync(app.Browser(), "/Account/Login", fields());
        await Captchas.SetAsync(app, CaptchaSettings.FailOpen, "true");
        var (open, _) = await PostFormAsync(app.Browser(), "/Account/Login?ReturnUrl=%2F", fields());

        closed.StatusCode.ShouldBe(HttpStatusCode.OK);
        html.ShouldContain(CaptchaUnavailable);
        open.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        var events = await SecurityEventsAsync();
        events.Select(e => (e.Succeeded, e.Reason)).ShouldBe([(false, SecurityReasons.CaptchaFailed), (true, SecurityReasons.CaptchaFailed), (true, null)]);
        events[0].Details!.ShouldContain(CaptchaFailures.Unavailable);
        events[1].Details!.ShouldContain("\"failOpen\":true");
    }

    [Fact]
    public async Task The_recovery_switch_turns_the_captcha_off()
    {
        await Captchas.UseAsync(app, _setup, CaptchaSettings.SignIn, CaptchaProviderType.Turnstile);
        app.App.Configuration[CaptchaVerifier.DisabledKey] = "true";
        try
        {
            using var page = await app.Browser().GetAsync("/Account/Login", Ct);
            (await page.Content.ReadAsStringAsync(Ct)).ShouldNotContain("data-captcha");
            Captchas.ShouldNotNameAnyProvider(page.Headers.GetValues("Content-Security-Policy").Single());

            (await LoginAsync(app.Browser(), "admin@acme.test", Password)).StatusCode.ShouldBe(HttpStatusCode.Redirect);
        }
        finally
        {
            app.App.Configuration[CaptchaVerifier.DisabledKey] = null;
        }
    }

    [Fact]
    public async Task Passkey_sign_ins_skip_the_captcha()
    {
        await Captchas.UseAsync(app, _setup, CaptchaSettings.SignIn, CaptchaProviderType.Turnstile);
        var browser = app.Browser();

        using var options = await PostWithTokenAsync(browser, "/Account/Login?handler=PasskeyOptions", await browser.GetStringAsync("/Account/Login", Ct));
        var (_, html) = await PostFormAsync(browser, "/Account/Login", new() { ["credential"] = "{\"id\":\"AAAA\"}" }, "Passkey");

        options.StatusCode.ShouldBe(HttpStatusCode.OK);
        html.ShouldContain("The passkey was not accepted.");
        html.ShouldNotContain(CaptchaRefused);
        app.CaptchaHttp.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(CaptchaProviderType.Turnstile, "data-language=\"de\"", "api.js\"")]
    [InlineData(CaptchaProviderType.FriendlyCaptcha, "lang=\"de\"", "site.min.js\"")]
    [InlineData(CaptchaProviderType.ReCaptchaV2, null, "api.js?hl=de\"")]
    [InlineData(CaptchaProviderType.HCaptcha, null, "api.js?hl=de\"")]
    [InlineData(CaptchaProviderType.ReCaptchaV3, null, "api.js?render=site-key-1&amp;hl=de\"")]
    public async Task The_widget_speaks_the_page_language_and_names_its_response_field(CaptchaProviderType type, string? attribute, string script)
    {
        await Captchas.UseAsync(app, _setup, CaptchaSettings.SignIn, type);
        var info = CaptchaProviderInfo.For(type);

        var html = await app.Browser().GetStringAsync("/Account/Login?ui-culture=de", Ct);

        html.ShouldContain(script);
        html.ShouldContain($"data-captcha=\"{type}\" data-response=\"{info.ResponseField}\"");
        if (attribute is not null)
        {
            html.ShouldContain($"data-sitekey=\"{Captchas.SiteKey}\" data-action=\"login\" data-theme=\"system\" {attribute}");
        }

        html.Contains("data-language=").ShouldBe(type == CaptchaProviderType.Turnstile);
        // auth.js shows the hint and keeps the form while a widget is unsolved; reCAPTCHA v3 has no widget to solve
        html.Contains("class=\"error captcha-missing\" role=\"alert\" hidden").ShouldBe(info.WidgetClass is not null);
    }

    [Fact]
    public void The_policy_stays_as_it_is_once_the_answer_has_started()
    {
        var headers = new HeaderDictionary { ["Content-Security-Policy"] = "default-src 'self'" };
        headers.IsReadOnly = true;
        var context = new DefaultHttpContext();
        context.Features.Set<IHttpResponseFeature>(new StartedResponse(headers));

        Should.NotThrow(() => AuthCaptcha.AllowInPolicy(context, CaptchaProviderInfo.For(CaptchaProviderType.Turnstile)));
        context.Response.Headers.ContentSecurityPolicy.ToString().ShouldBe("default-src 'self'");
    }

    [Fact]
    public async Task The_admin_test_page_renders_the_widget_with_the_test_action_only_inside_a_frame_of_a_client()
    {
        const string siteKey = "10000000-ffff-ffff-ffff-000000000001";
        var path = Pages.Account.CaptchaTestModel.Path + $"?type=HCaptcha&siteKey={siteKey}&theme=dark&origin=" + Uri.EscapeDataString("https://client.test/admin/sign-in");

        using var link = await app.Browser().GetAsync(path, Ct);
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("Sec-Fetch-Dest", "iframe");
        using var framed = await app.Browser().SendAsync(request, Ct);
        var html = await framed.Content.ReadAsStringAsync(Ct);

        link.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        framed.StatusCode.ShouldBe(HttpStatusCode.OK);
        html.ShouldContain("data-captcha-test data-origin=\"https://client.test\"");
        html.ShouldContain($"class=\"h-captcha\" data-sitekey=\"{siteKey}\" data-action=\"test\" data-theme=\"dark\"");
        framed.Headers.Contains("X-Frame-Options").ShouldBeFalse();
        var policy = framed.Headers.GetValues("Content-Security-Policy").Single();
        policy.ShouldContain("frame-ancestors https://client.test");
        policy.ShouldContain($"frame-src 'self' {string.Join(' ', CaptchaProviderInfo.For(CaptchaProviderType.HCaptcha).FrameSources)}");
        // the sign-in page itself stays unframeable
        (await app.Browser().GetAsync("/Account/Login", Ct)).Headers.GetValues("Content-Security-Policy").Single().ShouldContain("frame-ancestors 'none'");
    }

    [Theory]
    [InlineData("type=Nope&siteKey=k&origin=https%3A%2F%2Fclient.test")]
    [InlineData("type=Turnstile&origin=https%3A%2F%2Fclient.test")]
    [InlineData("type=Turnstile&siteKey=k%0Ax&origin=https%3A%2F%2Fclient.test")]
    [InlineData("type=Turnstile&siteKey=k&origin=javascript%3Aalert(1)")]
    [InlineData("type=Turnstile&siteKey=k")]
    // tokens never go to an origin that is no client
    [InlineData("type=Turnstile&siteKey=k&origin=https%3A%2F%2Fevil.test")]
    public async Task The_admin_test_page_answers_nothing_to_broken_requests(string query)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Pages.Account.CaptchaTestModel.Path + "?" + query);
        request.Headers.Add("Sec-Fetch-Dest", "iframe");

        using var response = await app.Browser().SendAsync(request, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    private sealed class StartedResponse(IHeaderDictionary headers) : IHttpResponseFeature
    {
        public int StatusCode { get; set; } = 200;

        public string? ReasonPhrase { get; set; }

        public IHeaderDictionary Headers { get; set; } = headers;

        public Stream Body { get; set; } = Stream.Null;

        public bool HasStarted => true;

        public void OnStarting(Func<object, Task> callback, object state)
        {
        }

        public void OnCompleted(Func<object, Task> callback, object state)
        {
        }
    }
}

/// <summary>Provider configurations and choices for the captcha tests.</summary>
internal static class Captchas
{
    public const string SiteKey = "site-key-1";
    public const string Secret = "secret-key-never-shown";

    public static IEnumerable<string> Origins(CaptchaProviderInfo info) => info.ScriptSources.Concat(info.FrameSources).Concat(info.ConnectSources).Concat(info.StyleSources);

    public static void ShouldNotNameAnyProvider(string policy)
    {
        foreach (var origin in CaptchaProviderInfo.All.SelectMany(Origins))
        {
            policy.ShouldNotContain(origin);
        }

        policy.ShouldNotContain("frame-src");
    }

    /// <summary>Creates a configuration of <paramref name="type"/> as the administrator and chooses it globally for <paramref name="setting"/>.</summary>
    public static async Task<Guid> UseAsync(AuthApp app, SetupResultDto setup, string setting, CaptchaProviderType type)
    {
        var saved = await OidcFlow.SendAsync(app, setup.AdminUserId, setup.TenantId,
            new SaveCaptchaProvider(null, new CaptchaProviderRequest($"Main {type}", type, SiteKey, Secret)));
        saved.IsSuccess.ShouldBeTrue();
        await SetAsync(app, setting, saved.Value.ToString());
        return saved.Value;
    }

    /// <summary>The proof-of-work puzzle the page carries in <c>data-challenge</c>.</summary>
    public static ProofOfWorkChallenge ProofOfWork(string html) =>
        System.Text.Json.JsonSerializer.Deserialize<ProofOfWorkChallenge>(WebUtility.HtmlDecode(
            System.Text.RegularExpressions.Regex.Match(html, "data-challenge=\"([^\"]+)\"").Groups[1].Value))!;

    public static async Task SetAsync(AuthApp app, string setting, string value)
    {
        await app.SetSettingAsync(setting, value);
        await app.App.Services.GetRequiredService<HybridCache>().RemoveByTagAsync("coworkee:settings", TestContext.Current.CancellationToken);
    }
}
