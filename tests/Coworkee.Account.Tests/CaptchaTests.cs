using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Coworkee.Account.Captcha;
using Coworkee.Contracts.Captcha;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Settings;
using Coworkee.Settings;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Account.Tests;

/// <summary>Provider configurations (system administrators only, secret keys never returned) and the server-side verification against each provider.</summary>
public sealed partial class CaptchaTests(AccountApp app) : IAsyncLifetime
{
    private const string Url = "/api/v1/captcha/providers";
    private const string Secret = "very-secret-key-123";

    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync()
    {
        _setup = await app.SetupAsync();
        // the reset database keeps no setting, the cache of the previous test might (Captcha.FailOpen)
        await app.App.Services.GetRequiredService<Microsoft.Extensions.Caching.Hybrid.HybridCache>().RemoveByTagAsync(ISettingProvider.CacheTag, Ct);
        app.CaptchaHttp.Requests.Clear();
        app.CaptchaHttp.Respond = _ => Json(new { success = true });
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    [Theory]
    [InlineData(CaptchaProviderType.ReCaptchaV2, "https://www.google.com/recaptcha/api/siteverify")]
    [InlineData(CaptchaProviderType.Turnstile, "https://challenges.cloudflare.com/turnstile/v0/siteverify")]
    [InlineData(CaptchaProviderType.HCaptcha, "https://api.hcaptcha.com/siteverify")]
    public async Task Form_providers_get_secret_token_and_address_and_pass_on_success(CaptchaProviderType type, string endpoint)
    {
        await UseAsync(CaptchaSettings.SignIn, await CreateAsync(type));

        var result = await VerifyAsync(CaptchaUse.SignIn, "tok-1", "203.0.113.7");

        result.Succeeded.ShouldBeTrue();
        var (request, body) = app.CaptchaHttp.Requests.Single();
        request.Method.ShouldBe(HttpMethod.Post);
        request.RequestUri!.ToString().ShouldBe(endpoint);
        var form = QueryHelpers.ParseQuery(body);
        form["secret"].ToString().ShouldBe(Secret);
        form["response"].ToString().ShouldBe("tok-1");
        form["remoteip"].ToString().ShouldBe("203.0.113.7");
        form.ContainsKey("sitekey").ShouldBe(type == CaptchaProviderType.HCaptcha);
        if (type == CaptchaProviderType.HCaptcha)
        {
            form["sitekey"].ToString().ShouldBe("site-key");
        }
    }

    [Fact]
    public async Task Friendly_captcha_gets_the_key_as_header_and_the_response_with_the_site_key_as_json()
    {
        await UseAsync(CaptchaSettings.Registration, await CreateAsync(CaptchaProviderType.FriendlyCaptcha));

        (await VerifyAsync(CaptchaUse.Registration, "frc-tok", null)).Succeeded.ShouldBeTrue();

        var (request, body) = app.CaptchaHttp.Requests.Single();
        request.RequestUri!.ToString().ShouldBe("https://global.frcapi.com/api/v2/captcha/siteverify");
        request.Headers.GetValues("X-API-Key").Single().ShouldBe(Secret);
        var json = JsonDocument.Parse(body).RootElement;
        json.GetProperty("response").GetString().ShouldBe("frc-tok");
        json.GetProperty("sitekey").GetString().ShouldBe("site-key");
        body.ShouldNotContain(Secret);
    }

    [Theory]
    [InlineData(CaptchaProviderType.ReCaptchaV2)]
    [InlineData(CaptchaProviderType.ReCaptchaV3)]
    [InlineData(CaptchaProviderType.Turnstile)]
    [InlineData(CaptchaProviderType.HCaptcha)]
    [InlineData(CaptchaProviderType.FriendlyCaptcha)]
    public async Task A_refused_token_fails_and_a_missing_one_fails_without_asking_the_provider(CaptchaProviderType type)
    {
        await UseAsync(CaptchaSettings.SignIn, await CreateAsync(type));
        app.CaptchaHttp.Respond = _ => type == CaptchaProviderType.FriendlyCaptcha
            ? Json(new { success = false, error = new { error_code = "response_invalid", detail = "invalid" } })
            : Json(new Dictionary<string, object> { ["success"] = false, ["error-codes"] = new[] { "invalid-input-response" } });

        (await VerifyAsync(CaptchaUse.SignIn, "forged", null)).ShouldBe(new CaptchaResult(false, CaptchaFailures.Rejected));
        (await VerifyAsync(CaptchaUse.SignIn, null, null)).ShouldBe(new CaptchaResult(false, CaptchaFailures.MissingToken));
        (await VerifyAsync(CaptchaUse.SignIn, "  ", null)).ShouldBe(new CaptchaResult(false, CaptchaFailures.MissingToken));
        (await VerifyAsync(CaptchaUse.SignIn, new string('x', CaptchaVerifier.MaxTokenLength + 1), null)).Succeeded.ShouldBeFalse();
        app.CaptchaHttp.Requests.Count.ShouldBe(1);
    }

    [Theory]
    [InlineData(0.9, "login", true, null)]
    [InlineData(0.6, "login", true, null)]
    [InlineData(0.3, "login", false, CaptchaFailures.LowScore)]
    [InlineData(0.9, "register", false, CaptchaFailures.WrongAction)]
    public async Task ReCaptcha_v3_needs_the_threshold_and_the_action_of_the_form(double score, string action, bool passes, string? failure)
    {
        await UseAsync(CaptchaSettings.SignIn, await CreateAsync(CaptchaProviderType.ReCaptchaV3, threshold: 0.6));
        app.CaptchaHttp.Respond = _ => Json(new { success = true, score, action });

        var result = await VerifyAsync(CaptchaUse.SignIn, "v3-tok", null);

        result.Succeeded.ShouldBe(passes);
        result.Failure.ShouldBe(failure);
        result.Score.ShouldBe(score);
    }

    [Fact]
    public async Task ReCaptcha_v3_without_a_threshold_uses_the_default()
    {
        await UseAsync(CaptchaSettings.Registration, await CreateAsync(CaptchaProviderType.ReCaptchaV3));
        app.CaptchaHttp.Respond = _ => Json(new { success = true, score = 0.4, action = CaptchaSettings.RegistrationAction });

        (await VerifyAsync(CaptchaUse.Registration, "v3", null)).Failure.ShouldBe(CaptchaFailures.LowScore);
        app.CaptchaHttp.Respond = _ => Json(new { success = true, score = 0.5, action = CaptchaSettings.RegistrationAction });
        (await VerifyAsync(CaptchaUse.Registration, "v3", null)).Succeeded.ShouldBeTrue();
    }

    public static TheoryData<string> Outages => ["timeout", "network", "status", "garbage", "unexpected"];

    [Theory]
    [MemberData(nameof(Outages))]
    public async Task An_unreachable_provider_refuses_unless_fail_open_is_on(string outage)
    {
        await UseAsync(CaptchaSettings.SignIn, await CreateAsync(CaptchaProviderType.Turnstile));
        app.CaptchaHttp.Respond = _ => outage switch
        {
            // HttpClient reports its own timeout as a TaskCanceledException
            "timeout" => throw new TaskCanceledException("timed out", new TimeoutException()),
            "network" => throw new HttpRequestException("no route"),
            "status" => new HttpResponseMessage(HttpStatusCode.BadGateway),
            // e.g. a circuit breaker's own exception or a stored key that is no valid header value
            "unexpected" => throw new InvalidOperationException("circuit open"),
            _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>", System.Text.Encoding.UTF8, "text/html") },
        };

        (await VerifyAsync(CaptchaUse.SignIn, "tok", null)).ShouldBe(new CaptchaResult(false, CaptchaFailures.Unavailable));

        await app.SetSettingAsync(CaptchaSettings.FailOpen, "true");
        (await VerifyAsync(CaptchaUse.SignIn, "tok", null)).ShouldBe(new CaptchaResult(true, CaptchaFailures.Unavailable));
    }

    [Fact]
    public void The_verify_client_gives_up_after_five_seconds() =>
        app.App.Services.GetRequiredService<IHttpClientFactory>().CreateClient(CaptchaVerifier.HttpClientName).Timeout.ShouldBe(TimeSpan.FromSeconds(5));

    [Fact]
    public async Task Without_a_chosen_or_enabled_provider_there_is_no_challenge_and_nothing_to_verify()
    {
        (await ChallengeAsync(CaptchaUse.SignIn)).ShouldBeNull();
        (await VerifyAsync(CaptchaUse.SignIn, null, null)).Succeeded.ShouldBeTrue();

        var id = await CreateAsync(CaptchaProviderType.HCaptcha, enabled: false);
        await UseAsync(CaptchaSettings.SignIn, id);
        (await ChallengeAsync(CaptchaUse.SignIn)).ShouldBeNull();
        (await VerifyAsync(CaptchaUse.SignIn, null, null)).Succeeded.ShouldBeTrue();
        (await ChallengeAsync(CaptchaUse.Registration)).ShouldBeNull();
        app.CaptchaHttp.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_widget_choice_is_its_own_setting()
    {
        await UseAsync(CaptchaSettings.SignIn, await CreateAsync(CaptchaProviderType.Turnstile));
        var id = await CreateAsync(CaptchaProviderType.ReCaptchaV3);

        (await ChallengeAsync(CaptchaUse.Widget)).ShouldBeNull();
        (await VerifyAsync(CaptchaUse.Widget, null, null)).ShouldBe(CaptchaResult.NotRequired);

        await UseAsync(CaptchaSettings.Widgets, id);
        (await ChallengeAsync(CaptchaUse.Widget))!.Action.ShouldBe(CaptchaSettings.WidgetAction);
        app.CaptchaHttp.Respond = _ => Json(new { success = true, score = 0.9, action = CaptchaSettings.SignInAction });
        (await VerifyAsync(CaptchaUse.Widget, "v3", null)).Failure.ShouldBe(CaptchaFailures.WrongAction);
        app.CaptchaHttp.Respond = _ => Json(new { success = true, score = 0.9, action = CaptchaSettings.WidgetAction });
        (await VerifyAsync(CaptchaUse.Widget, "v3", null)).Succeeded.ShouldBeTrue();
        // in use by the widgets alone: not deleted
        (await Admin.DeleteAsync($"{Url}/{id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task An_unknown_use_is_a_programming_error_not_the_widgets_captcha()
    {
        await UseAsync(CaptchaSettings.Widgets, await CreateAsync(CaptchaProviderType.Turnstile));

        await Should.ThrowAsync<ArgumentOutOfRangeException>(() => ChallengeAsync((CaptchaUse)99));
        await Should.ThrowAsync<ArgumentOutOfRangeException>(() => VerifyAsync((CaptchaUse)99, "tok", null));
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("not-a-guid")]
    [InlineData("lost-key-ring")]
    [InlineData("damaged-json")]
    public async Task A_chosen_configuration_that_cannot_be_found_or_read_refuses_unless_fail_open_is_on(string damage)
    {
        await app.SetSettingAsync(CaptchaSettings.SignIn, damage == "not-a-guid" ? "nonsense" : Guid.NewGuid().ToString());
        if (damage == "lost-key-ring")
        {
            // what a value encrypted under another key ring reads as
            await app.SetSettingAsync(CaptchaSettings.Providers, "CfDJ8-encrypted-elsewhere");
        }
        else if (damage == "damaged-json")
        {
            await app.SetSettingAsync(CaptchaSettings.Providers, app.App.Services.GetRequiredService<SettingProtector>().Protect("[{\"id\": "));
        }

        (await ChallengeAsync(CaptchaUse.SignIn)).ShouldBeNull();
        (await VerifyAsync(CaptchaUse.SignIn, "tok", null)).ShouldBe(new CaptchaResult(false, CaptchaFailures.Unavailable));
        (await VerifyAsync(CaptchaUse.Registration, null, null)).ShouldBe(CaptchaResult.NotRequired);

        await app.SetSettingAsync(CaptchaSettings.FailOpen, "true");
        (await VerifyAsync(CaptchaUse.SignIn, "tok", null)).ShouldBe(new CaptchaResult(true, CaptchaFailures.Unavailable));
        app.CaptchaHttp.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_tenants_own_choice_wins_and_its_empty_value_inherits_the_global_one()
    {
        var global = await CreateAsync(CaptchaProviderType.Turnstile);
        var own = await CreateAsync(CaptchaProviderType.HCaptcha);
        await UseAsync(CaptchaSettings.SignIn, global);
        var (otherAdmin, otherTenant) = await app.CreateTenantAdminAsync();

        await app.SetSettingAsync(CaptchaSettings.SignIn, string.Empty, otherTenant);
        (await ChallengeAsync(CaptchaUse.SignIn, otherAdmin, otherTenant))!.Type.ShouldBe(CaptchaProviderType.Turnstile);

        await app.InScopeAsync(null, null, async sp =>
        {
            var db = sp.GetRequiredService<AccountTestDbContext>();
            (await db.Set<SettingValue>().SingleAsync(v => v.Name == CaptchaSettings.SignIn && v.ScopeKey == otherTenant, Ct)).Value = own.ToString();
            return await db.SaveChangesAsync(Ct);
        });
        (await ChallengeAsync(CaptchaUse.SignIn, otherAdmin, otherTenant))!.Type.ShouldBe(CaptchaProviderType.HCaptcha);
        (await ChallengeAsync(CaptchaUse.SignIn))!.Type.ShouldBe(CaptchaProviderType.Turnstile);
        (await Admin.DeleteAsync($"{Url}/{own}", Ct)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task The_configuration_switch_turns_every_captcha_off_for_recovery()
    {
        await UseAsync(CaptchaSettings.SignIn, await CreateAsync(CaptchaProviderType.Turnstile));
        app.CaptchaHttp.Respond = _ => throw new HttpRequestException("down");
        app.App.Configuration[CaptchaVerifier.DisabledKey] = "true";
        try
        {
            (await ChallengeAsync(CaptchaUse.SignIn)).ShouldBeNull();
            (await VerifyAsync(CaptchaUse.SignIn, null, null)).ShouldBe(CaptchaResult.NotRequired);
        }
        finally
        {
            app.App.Configuration[CaptchaVerifier.DisabledKey] = null;
        }

        (await VerifyAsync(CaptchaUse.SignIn, "tok", null)).ShouldBe(new CaptchaResult(false, CaptchaFailures.Unavailable));
    }

    public static TheoryData<CaptchaProviderType, string> ConfigurationErrors => new()
    {
        { CaptchaProviderType.ReCaptchaV2, "invalid-input-secret" },
        { CaptchaProviderType.ReCaptchaV3, "missing-input-secret" },
        { CaptchaProviderType.Turnstile, "invalid-input-secret" },
        // Turnstile sends a wrong secret key's answer with status 400
        { CaptchaProviderType.Turnstile, "400:invalid-input-secret" },
        { CaptchaProviderType.Turnstile, "400:invalid-parsed-secret" },
        { CaptchaProviderType.HCaptcha, "sitekey-secret-mismatch" },
        // https://developer.friendlycaptcha.com/docs/v2/api/siteverify
        { CaptchaProviderType.FriendlyCaptcha, "401:auth_invalid" },
        { CaptchaProviderType.FriendlyCaptcha, "401:auth_required" },
        { CaptchaProviderType.FriendlyCaptcha, "400:sitekey_invalid" },
    };

    [Theory]
    [MemberData(nameof(ConfigurationErrors))]
    public async Task A_refused_configuration_is_misconfigured_for_every_provider_and_fail_open_decides(CaptchaProviderType type, string error)
    {
        var id = await CreateAsync(type);
        await UseAsync(CaptchaSettings.SignIn, id);
        var (status, code) = error.Split(':') is [var s, var c] ? ((HttpStatusCode)int.Parse(s), c) : (HttpStatusCode.OK, error);
        app.CaptchaHttp.Respond = _ => Answer(type, status, code);

        (await VerifyAsync(CaptchaUse.SignIn, "tok", null)).ShouldBe(new CaptchaResult(false, CaptchaFailures.Misconfigured));
        (await TestAsync(id)).ShouldBe(new CaptchaTestResultDto(false, CaptchaFailures.Misconfigured, null));

        await app.SetSettingAsync(CaptchaSettings.FailOpen, "true");
        (await VerifyAsync(CaptchaUse.SignIn, "tok", null)).ShouldBe(new CaptchaResult(true, CaptchaFailures.Misconfigured));
        // the test shows the real answer, fail-open or not
        (await TestAsync(id)).ShouldBe(new CaptchaTestResultDto(false, CaptchaFailures.Misconfigured, null));
    }

    // the providers asked over HTTP; the self-hosted proof of work asks nobody (CaptchaTests.ProofOfWork.cs)
    public static TheoryData<CaptchaProviderType> Types => [.. Enum.GetValues<CaptchaProviderType>().Where(t => CaptchaProviderInfo.For(t).NeedsKeys)];

    [Theory]
    [MemberData(nameof(Types))]
    public async Task Rate_limiting_is_an_outage_even_with_a_refusal_in_the_body(CaptchaProviderType type)
    {
        await UseAsync(CaptchaSettings.SignIn, await CreateAsync(type));
        app.CaptchaHttp.Respond = _ => Answer(type, HttpStatusCode.TooManyRequests, type == CaptchaProviderType.FriendlyCaptcha ? "rate_limited" : "rate-limited");

        (await VerifyAsync(CaptchaUse.SignIn, "tok", null)).ShouldBe(new CaptchaResult(false, CaptchaFailures.Unavailable));
        await app.SetSettingAsync(CaptchaSettings.FailOpen, "true");
        (await VerifyAsync(CaptchaUse.SignIn, "tok", null)).ShouldBe(new CaptchaResult(true, CaptchaFailures.Unavailable));
    }

    public static TheoryData<CaptchaProviderType, string> TokenClientErrors => new()
    {
        { CaptchaProviderType.ReCaptchaV2, "bad-request" },
        { CaptchaProviderType.ReCaptchaV3, "invalid-input-response" },
        { CaptchaProviderType.Turnstile, "bad-request" },
        { CaptchaProviderType.HCaptcha, "invalid-input-response" },
        { CaptchaProviderType.FriendlyCaptcha, "bad_request" },
        { CaptchaProviderType.FriendlyCaptcha, "response_missing" },
        // no readable body at all
        { CaptchaProviderType.Turnstile, "" },
        { CaptchaProviderType.FriendlyCaptcha, "" },
    };

    [Theory]
    [MemberData(nameof(TokenClientErrors))]
    public async Task A_client_error_about_the_token_is_refused_even_with_fail_open_on(CaptchaProviderType type, string code)
    {
        await UseAsync(CaptchaSettings.SignIn, await CreateAsync(type));
        await app.SetSettingAsync(CaptchaSettings.FailOpen, "true");
        // e.g. an overlong or odd token a bot chose so that the provider answers 400: fail-open must not let it through
        app.CaptchaHttp.Respond = _ => code.Length == 0
            ? new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent("<html>", System.Text.Encoding.UTF8, "text/html") }
            : Answer(type, HttpStatusCode.BadRequest, code);

        (await VerifyAsync(CaptchaUse.SignIn, "tok", null)).ShouldBe(new CaptchaResult(false, CaptchaFailures.Rejected));
    }

    [Fact]
    public async Task The_verify_client_runs_without_the_apps_default_handlers()
    {
        var services = new ServiceCollection().AddLogging();
        // an app's defaults (the template adds retries and a circuit breaker to every client)
        services.ConfigureHttpClientDefaults(client => client.AddHttpMessageHandler(() => new ThrowingHandler()));
        CaptchaVerifier.AddHttpClient(services);
        var stub = new StubHttpHandler();
        services.AddHttpClient(CaptchaVerifier.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => stub);
        await using var provider = services.BuildServiceProvider();

        var response = await provider.GetRequiredService<IHttpClientFactory>().CreateClient(CaptchaVerifier.HttpClientName).GetAsync("https://verify.test/", Ct);

        response.IsSuccessStatusCode.ShouldBeTrue();
        stub.Requests.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Keys_with_line_breaks_are_refused()
    {
        (await Admin.PostAsJsonAsync(Url, new CaptchaProviderRequest("Header", CaptchaProviderType.FriendlyCaptcha, "site", "key\r\nX-Evil: 1"), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Admin.PostAsJsonAsync(Url, new CaptchaProviderRequest("Header", CaptchaProviderType.Turnstile, "site\n", Secret), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task The_challenge_tells_the_page_type_site_key_script_field_and_action_but_no_secret()
    {
        await UseAsync(CaptchaSettings.Registration, await CreateAsync(CaptchaProviderType.ReCaptchaV3));

        var challenge = (await ChallengeAsync(CaptchaUse.Registration))!;

        challenge.Type.ShouldBe(CaptchaProviderType.ReCaptchaV3);
        challenge.SiteKey.ShouldBe("site-key");
        challenge.Action.ShouldBe(CaptchaSettings.RegistrationAction);
        challenge.ScriptUrl.ShouldBe("https://www.google.com/recaptcha/api.js?render=site-key");
        challenge.Info.ResponseField.ShouldBe("g-recaptcha-response");
        JsonSerializer.Serialize(challenge).ShouldNotContain(Secret);
        challenge.ToString().ShouldNotContain(Secret);
    }

    [Fact]
    public async Task The_secret_key_is_stored_encrypted_and_no_api_returns_it()
    {
        var id = await CreateAsync(CaptchaProviderType.Turnstile);

        var list = await Admin.GetStringAsync(Url, Ct);
        list.ShouldNotContain(Secret);
        var provider = JsonSerializer.Deserialize<List<CaptchaProviderDto>>(list, JsonSerializerOptions.Web)!.Single();
        provider.ShouldBe(new CaptchaProviderDto(id, "Main Turnstile", CaptchaProviderType.Turnstile, "site-key", true, null, true));

        var global = await Admin.GetStringAsync("/api/v1/settings/global", Ct);
        global.ShouldNotContain(Secret);
        global.ShouldNotContain("site-key");
        var stored = await app.InScopeAsync(null, null, sp =>
            sp.GetRequiredService<AccountTestDbContext>().Set<SettingValue>().AsNoTracking().SingleAsync(s => s.Name == CaptchaSettings.Providers, Ct));
        stored.Value!.ShouldNotContain(Secret);
        (await Admin.GetStringAsync("/api/v1/settings/definitions", Ct)).ShouldNotContain(Secret);
    }

    [Fact]
    public async Task Changing_a_configuration_without_a_new_secret_keeps_the_stored_one_unless_the_type_changes()
    {
        var id = await CreateAsync(CaptchaProviderType.HCaptcha);

        (await Admin.PutAsJsonAsync($"{Url}/{id}", new CaptchaProviderRequest("Renamed", CaptchaProviderType.HCaptcha, "other-site"), Ct)).EnsureSuccessStatusCode();
        (await Admin.PutAsJsonAsync($"{Url}/{id}", new CaptchaProviderRequest("Renamed", CaptchaProviderType.Turnstile, "other-site"), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        await UseAsync(CaptchaSettings.SignIn, id);
        (await VerifyAsync(CaptchaUse.SignIn, "t", null)).Succeeded.ShouldBeTrue();
        QueryHelpers.ParseQuery(app.CaptchaHttp.Requests.Single().Body)["secret"].ToString().ShouldBe(Secret);
        (await ChallengeAsync(CaptchaUse.SignIn))!.SiteKey.ShouldBe("other-site");
    }

    [Fact]
    public async Task Invalid_configurations_are_refused()
    {
        (await Admin.PostAsJsonAsync(Url, new CaptchaProviderRequest("No secret", CaptchaProviderType.Turnstile, "site"), Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Admin.PostAsJsonAsync(Url, new CaptchaProviderRequest("", CaptchaProviderType.Turnstile, "site", Secret), Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Admin.PostAsJsonAsync(Url, new CaptchaProviderRequest("No site", CaptchaProviderType.Turnstile, " ", Secret), Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Admin.PostAsJsonAsync(Url, new CaptchaProviderRequest("Score", CaptchaProviderType.ReCaptchaV3, "site", Secret, 1.5), Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Admin.PutAsJsonAsync($"{Url}/{Guid.NewGuid()}", new CaptchaProviderRequest("Gone", CaptchaProviderType.Turnstile, "site", Secret), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_configuration_in_use_is_not_deleted()
    {
        var used = await CreateAsync(CaptchaProviderType.Turnstile);
        var unused = await CreateAsync(CaptchaProviderType.HCaptcha);
        await UseAsync(CaptchaSettings.Registration, used);

        (await Admin.DeleteAsync($"{Url}/{used}", Ct)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await Admin.DeleteAsync($"{Url}/{unused}", Ct)).EnsureSuccessStatusCode();
        (await Admin.DeleteAsync($"{Url}/{unused}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        var ids = (await Admin.GetFromJsonAsync<List<CaptchaProviderDto>>(Url, Ct))!.Select(p => p.Id);
        ids.ShouldBe([used]);
    }

    [Fact]
    public async Task The_test_verifies_a_solved_token_against_a_stored_configuration_with_the_test_action()
    {
        var id = await CreateAsync(CaptchaProviderType.ReCaptchaV3);
        app.CaptchaHttp.Respond = _ => Json(new { success = true, score = 0.8, action = CaptchaSettings.TestAction });

        var response = await Admin.PostAsJsonAsync($"{Url}/{id}/test", new CaptchaTestRequest("solved"), Ct);

        response.EnsureSuccessStatusCode();
        (await response.Content.ReadFromJsonAsync<CaptchaTestResultDto>(Ct)).ShouldBe(new CaptchaTestResultDto(true, null, 0.8));
        app.CaptchaHttp.Respond = _ => Json(new { success = false });
        (await (await Admin.PostAsJsonAsync($"{Url}/{id}/test", new CaptchaTestRequest("bad"), Ct)).Content.ReadFromJsonAsync<CaptchaTestResultDto>(Ct))
            .ShouldBe(new CaptchaTestResultDto(false, CaptchaFailures.Rejected, null));
        (await Admin.PostAsJsonAsync($"{Url}/{Guid.NewGuid()}/test", new CaptchaTestRequest("x"), Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Only_settings_managers_of_the_system_tenant_reach_the_configurations()
    {
        var id = await CreateAsync(CaptchaProviderType.Turnstile);
        var (otherAdmin, otherTenant) = await app.CreateTenantAdminAsync();
        var plain = await PlainUserAsync();

        foreach (var caller in new[] { app.As(otherAdmin, otherTenant), app.As(plain, _setup.TenantId) })
        {
            (await caller.GetAsync(Url, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await caller.PostAsJsonAsync(Url, Request(CaptchaProviderType.Turnstile), Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await caller.PutAsJsonAsync($"{Url}/{id}", Request(CaptchaProviderType.Turnstile), Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await caller.DeleteAsync($"{Url}/{id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await caller.PostAsJsonAsync($"{Url}/{id}/test", new CaptchaTestRequest("t"), Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        (await Admin.GetFromJsonAsync<List<CaptchaProviderDto>>(Url, Ct))!.Single().Name.ShouldBe("Main Turnstile");
        app.CaptchaHttp.Requests.ShouldBeEmpty();
    }

    [Fact]
    public void The_settings_live_on_the_sign_in_page_and_only_the_choices_allow_a_tenant_override()
    {
        var definitions = app.App.Services.GetRequiredService<ISettingDefinitionManager>();
        definitions.Find(CaptchaSettings.Providers)!.IsEncrypted.ShouldBeTrue();
        definitions.Find(CaptchaSettings.Providers)!.Scopes.ShouldBe([SettingScope.Global]);
        definitions.Find(CaptchaSettings.FailOpen)!.Scopes.ShouldBe([SettingScope.Global]);
        definitions.Find(CaptchaSettings.FailOpen)!.DefaultValue.ShouldBe("false");
        definitions.Find(CaptchaSettings.SignIn)!.Scopes.ShouldBe([SettingScope.Global, SettingScope.Tenant]);
        definitions.Find(CaptchaSettings.Registration)!.Scopes.ShouldBe([SettingScope.Global, SettingScope.Tenant]);
        // widgets run on other sites before anybody signs in: one global choice
        definitions.Find(CaptchaSettings.Widgets)!.Scopes.ShouldBe([SettingScope.Global]);
        definitions.Find(CaptchaSettings.Widgets)!.DefaultValue.ShouldBe(string.Empty);
        definitions.All.Where(d => d.Name.StartsWith("Captcha.", StringComparison.Ordinal)).ShouldAllBe(d => !d.IsClientVisible && d.Group == "Captcha");
        definitions.Groups.Single(g => g.Name == "Captcha").Page.ShouldBe("/admin/sign-in");
    }

    private static CaptchaProviderRequest Request(CaptchaProviderType type, double? threshold = null, bool enabled = true) =>
        new($"Main {type}", type, "site-key", Secret, threshold, enabled);

    private async Task<Guid> CreateAsync(CaptchaProviderType type, double? threshold = null, bool enabled = true)
    {
        var response = await Admin.PostAsJsonAsync(Url, Request(type, threshold, enabled), Ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<Guid>(Ct);
    }

    private async Task UseAsync(string setting, Guid id) =>
        (await Admin.PutAsJsonAsync("/api/v1/settings/global", new SetSettingsRequest(new Dictionary<string, string?> { [setting] = id.ToString() }), Ct)).EnsureSuccessStatusCode();

    private Task<CaptchaResult> VerifyAsync(CaptchaUse use, string? token, string? remoteIp) =>
        app.InScopeAsync(null, null, sp => sp.GetRequiredService<CaptchaVerifier>().VerifyAsync(use, token, remoteIp, Ct));

    private Task<CaptchaChallenge?> ChallengeAsync(CaptchaUse use, Guid? userId = null, Guid? tenantId = null) =>
        app.InScopeAsync(userId, tenantId, sp => sp.GetRequiredService<CaptchaVerifier>().GetChallengeAsync(use, Ct));

    private async Task<CaptchaTestResultDto?> TestAsync(Guid id) =>
        await (await Admin.PostAsJsonAsync($"{Url}/{id}/test", new CaptchaTestRequest("tok"), Ct)).Content.ReadFromJsonAsync<CaptchaTestResultDto>(Ct);

    private sealed class ThrowingHandler : DelegatingHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("an app default handler ran");
    }

    private Task<Guid> PlainUserAsync() => app.InScopeAsync(null, null, async sp =>
    {
        var db = sp.GetRequiredService<AccountTestDbContext>();
        var email = $"user-{Guid.NewGuid():N}@acme.test";
        var user = new Coworkee.Identity.Domain.User { TenantId = _setup.TenantId, UserName = email, NormalizedUserName = email.ToUpperInvariant(), Email = email, NormalizedEmail = email.ToUpperInvariant() };
        db.Add(user);
        await db.SaveChangesAsync(Ct);
        return user.Id;
    });

    private static HttpResponseMessage Json(object body) => new(HttpStatusCode.OK) { Content = JsonContent.Create(body) };

    // a refusal in the provider's own shape: Friendly Captcha's error object, else the error-codes list
    private static HttpResponseMessage Answer(CaptchaProviderType type, HttpStatusCode status, string code) => new(status)
    {
        Content = type == CaptchaProviderType.FriendlyCaptcha
            ? JsonContent.Create(new { success = false, error = new { error_code = code } })
            : JsonContent.Create(new Dictionary<string, object> { ["success"] = false, ["error-codes"] = new[] { code } }),
    };
}
