using System.Net;
using System.Net.Http.Json;
using Coworkee.Contracts.Auditing;
using Coworkee.Contracts.Captcha;
using Coworkee.Testing;

namespace Coworkee.AuthServer.Tests;

/// <summary>The self-hosted proof of work on the sign-in: the puzzle in the page, the worker, the fresh puzzle, the check of the solved token.</summary>
public sealed partial class AccountPagesTests
{
    private async Task<(HttpResponseMessage Response, string Html)> SignInWithProofOfWorkAsync(HttpClient browser, Func<ProofOfWorkChallenge, string?> token)
    {
        var page = await browser.GetStringAsync("/Account/Login", Ct);
        var fields = new Dictionary<string, string>
        {
            ["Input.Email"] = "admin@acme.test",
            ["Input.Password"] = Password,
            ["__RequestVerificationToken"] = Antiforgery().Match(page).Groups[1].Value,
        };
        if (token(Captchas.ProofOfWork(page)) is { } value)
        {
            fields["pow-captcha-response"] = value;
        }

        var response = await browser.PostAsync("/Account/Login?ReturnUrl=%2F", new FormUrlEncodedContent(fields), Ct);
        return (response, await response.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task The_proof_of_work_puts_its_puzzle_in_the_sign_in_and_names_no_origin_in_the_policy()
    {
        await Captchas.UseAsync(app, _setup, CaptchaSettings.SignIn, CaptchaProviderType.ProofOfWork);

        using var response = await app.Browser().GetAsync("/Account/Login?ui-culture=de", Ct);
        var html = await response.Content.ReadAsStringAsync(Ct);

        html.ShouldContain("data-captcha=\"ProofOfWork\" data-response=\"pow-captcha-response\"");
        html.ShouldContain("class=\"pow-captcha\" data-state=\"verifying\"");
        html.ShouldContain($"data-worker=\"{WebUtility.HtmlEncode(AuthAssets.Url("pow-worker.js"))}\"");
        html.ShouldContain("data-refresh=\"/Account/Login?handler=Challenge\"");
        html.ShouldContain("<input type=\"hidden\" name=\"pow-captcha-response\" />");
        // the page's language, a status the screen reader announces
        WebUtility.HtmlDecode(html).ShouldContain("data-text-verified=\"Geprüft\"");
        WebUtility.HtmlDecode(html).ShouldContain("<span class=\"pow-status\" role=\"status\">Wird geprüft…</span>");
        // the failure says what to do next; the page measures the puzzle's age by the lifetime, not by the device clock
        WebUtility.HtmlDecode(html).ShouldContain("data-text-failed=\"Die Sicherheitsprüfung ist fehlgeschlagen. Laden Sie die Seite neu, um es erneut zu versuchen.\"");
        html.ShouldContain($"data-lifetime=\"{CaptchaSettings.ProofOfWorkLifetime}\"");
        // the alert is there from the start and empty, so its text is announced when the check fails
        html.ShouldContain("<span class=\"pow-alert\" role=\"alert\"></span>");
        html.ShouldNotContain("<script src=\"\"");
        html.ShouldNotContain(Captchas.Secret);
        var challenge = Captchas.ProofOfWork(html);
        challenge.MaxNumber.ShouldBe(CaptchaSettings.DefaultDifficulty);
        challenge.Salt.ShouldEndWith("&action=login&");
        Captchas.ShouldNotNameAnyProvider(response.Headers.GetValues("Content-Security-Policy").Single());
        // the worker comes from the own origin, which script-src 'self' allows
        using var worker = await app.Browser().GetAsync(AuthAssets.Url("pow-worker.js"), Ct);
        worker.StatusCode.ShouldBe(HttpStatusCode.OK);
        worker.Content.Headers.ContentType!.MediaType.ShouldBe("text/javascript");
    }

    [Fact]
    public async Task A_solved_puzzle_signs_in_once_and_a_replayed_or_missing_one_is_refused_and_logged()
    {
        await Captchas.UseAsync(app, _setup, CaptchaSettings.SignIn, CaptchaProviderType.ProofOfWork);
        string? solved = null;

        var (passed, _) = await SignInWithProofOfWorkAsync(app.Browser(), c => solved = ProofOfWorkSolver.Solve(c));
        var (replayed, replayedHtml) = await SignInWithProofOfWorkAsync(app.Browser(), _ => solved);
        var (missing, missingHtml) = await SignInWithProofOfWorkAsync(app.Browser(), _ => null);
        var (wrong, wrongHtml) = await SignInWithProofOfWorkAsync(app.Browser(), c => ProofOfWorkSolver.Token(c, ProofOfWorkSolver.Find(c) + 1));

        passed.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        foreach (var (response, html) in new[] { (replayed, replayedHtml), (missing, missingHtml), (wrong, wrongHtml) })
        {
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            html.ShouldContain(CaptchaRefused);
            // a fresh puzzle for the next try
            Captchas.ProofOfWork(html).Challenge.ShouldNotBeNullOrEmpty();
        }

        app.CaptchaHttp.Requests.ShouldBeEmpty();
        var events = await SecurityEventsAsync();
        events.Select(e => (e.Succeeded, e.Reason)).ShouldBe([(true, null), (false, SecurityReasons.CaptchaFailed), (false, SecurityReasons.CaptchaFailed), (false, SecurityReasons.CaptchaFailed)]);
        events[1].Details!.ShouldContain(CaptchaFailures.Rejected);
        events[2].Details!.ShouldContain(CaptchaFailures.MissingToken);
        events.ShouldAllBe(e => e.Details == null || !e.Details.Contains(solved!));
    }

    [Fact]
    public async Task An_expired_page_gets_a_fresh_puzzle_from_its_handler()
    {
        using var none = await app.Browser().GetAsync("/Account/Login?handler=Challenge", Ct);
        await Captchas.UseAsync(app, _setup, CaptchaSettings.SignIn, CaptchaProviderType.ProofOfWork);

        using var fresh = await app.Browser().GetAsync("/Account/Login?handler=Challenge", Ct);
        var challenge = await fresh.Content.ReadFromJsonAsync<ProofOfWorkChallenge>(Ct);

        none.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        fresh.StatusCode.ShouldBe(HttpStatusCode.OK);
        fresh.Headers.CacheControl!.NoStore.ShouldBeTrue();
        challenge!.Salt.ShouldEndWith("&action=login&");
        // it signs in like the page's own
        using var browser = app.Browser();
        var form = await browser.GetStringAsync("/Account/Login", Ct);
        using var response = await browser.PostAsync("/Account/Login?ReturnUrl=%2F", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Input.Email"] = "admin@acme.test",
            ["Input.Password"] = Password,
            ["__RequestVerificationToken"] = Antiforgery().Match(form).Groups[1].Value,
            ["pow-captcha-response"] = ProofOfWorkSolver.Solve(challenge),
        }), Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        Captchas.ProofOfWork(form).Challenge.ShouldNotBe(challenge.Challenge);
    }

    [Fact]
    public async Task The_admin_test_page_signs_a_test_puzzle_with_the_stored_configuration()
    {
        var id = await Captchas.UseAsync(app, _setup, CaptchaSettings.SignIn, CaptchaProviderType.ProofOfWork);
        var origin = Uri.EscapeDataString("https://client.test/admin/sign-in");

        var html = await FramedAsync($"type=ProofOfWork&provider={id}&theme=dark&origin={origin}", HttpStatusCode.OK);

        html.ShouldContain("<body data-theme=\"dark\">");
        html.ShouldContain("data-captcha-test data-origin=\"https://client.test\"");
        html.ShouldContain("class=\"pow-captcha\"");
        // the test runs once: no fresh puzzles (Razor writes data- attributes also without a value)
        html.ShouldContain("data-refresh=\"\"");
        Captchas.ProofOfWork(html).Salt.ShouldEndWith("&action=test&");
        // no site key needed, but the configuration
        await FramedAsync($"type=ProofOfWork&origin={origin}", HttpStatusCode.NotFound);
        await FramedAsync($"type=ProofOfWork&provider={Guid.NewGuid()}&origin={origin}", HttpStatusCode.NotFound);
        await FramedAsync($"type=ProofOfWork&provider={id}&origin=https%3A%2F%2Fevil.test", HttpStatusCode.NotFound);
    }

    private async Task<string> FramedAsync(string query, HttpStatusCode status)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Pages.Account.CaptchaTestModel.Path + "?" + query);
        request.Headers.Add("Sec-Fetch-Dest", "iframe");
        using var response = await app.Browser().SendAsync(request, Ct);
        response.StatusCode.ShouldBe(status);
        return await response.Content.ReadAsStringAsync(Ct);
    }
}
