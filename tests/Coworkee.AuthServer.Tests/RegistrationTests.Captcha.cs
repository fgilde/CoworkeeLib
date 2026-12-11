using Coworkee.Account;
using Coworkee.Contracts.Auditing;
using Coworkee.Contracts.Captcha;
using Coworkee.Contracts.Settings;
using Coworkee.Identity.Domain;
using Coworkee.Infrastructure.Auditing;
using Coworkee.Testing;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.AuthServer.Tests;

public sealed partial class RegistrationTests
{
    private static readonly (string, string, string, int) Passport = ("Document0", "passport.png", "image/png", 10);

    [Fact]
    public async Task The_captcha_shows_on_the_last_step_only_and_its_token_is_checked_before_the_account_is_created()
    {
        await Captchas.UseAsync(app, _setup, CaptchaSettings.Registration, CaptchaProviderType.FriendlyCaptcha);
        var wizard = new RegistrationWizard(app.Browser());

        (await wizard.StartAsync()).Html.ShouldNotContain("data-captcha");
        await wizard.FillAsync("nia@acme.test");
        wizard.Step.ShouldBe("documents");
        wizard.Html.ShouldContain("data-captcha=\"FriendlyCaptcha\"");
        wizard.Html.ShouldContain("class=\"frc-captcha\" data-sitekey=\"site-key-1\"");
        wizard.Html.ShouldContain("type=\"module\"");

        await wizard.SubmitAsync(Passport);
        wizard.Step.ShouldBe("documents");
        wizard.Errors.ShouldBe(["Complete the security check and try again."]);
        (await app.InDbAsync(db => db.Set<User>().AnyAsync(u => u.Email == "nia@acme.test", Ct))).ShouldBeFalse();

        await wizard.SubmitAsync([("frc-captcha-response", "solved")], Passport);
        wizard.Html.ShouldContain("Check your inbox to confirm your email address.");
        (await app.InDbAsync(db => db.Set<User>().AnyAsync(u => u.Email == "nia@acme.test", Ct))).ShouldBeTrue();
        app.CaptchaHttp.Requests.ShouldHaveSingleItem().Url.ShouldBe(new Uri("https://global.frcapi.com/api/v2/captcha/siteverify"));
        var refused = (await app.InDbAsync(db => db.Set<SecurityEvent>().Where(e => e.Reason == SecurityReasons.CaptchaFailed).ToListAsync(Ct))).ShouldHaveSingleItem();
        (refused.Action, refused.Succeeded, refused.UserId).ShouldBe((SecurityActions.Registration, false, null));
        refused.Details!.ShouldContain("nia@acme.test");
        refused.Details!.ShouldContain(CaptchaFailures.MissingToken);
    }

    [Fact]
    public async Task The_proof_of_work_on_the_last_step_creates_the_account_with_a_solved_puzzle_only()
    {
        var id = await Captchas.UseAsync(app, _setup, CaptchaSettings.Registration, CaptchaProviderType.ProofOfWork);
        var browser = app.Browser();
        var wizard = await new RegistrationWizard(browser).FillAsync("pia@acme.test");
        var challenge = Captchas.ProofOfWork(wizard.Html);
        wizard.Html.ShouldContain("data-refresh=\"/Account/Register?handler=Challenge\"");
        challenge.Salt.ShouldEndWith("&action=register&");

        // a puzzle of the sign-in (the same configuration) is refused here
        await Captchas.SetAsync(app, CaptchaSettings.SignIn, id.ToString());
        var signIn = Captchas.ProofOfWork(await app.Browser().GetStringAsync("/Account/Login", Ct));
        await wizard.SubmitAsync([("pow-captcha-response", ProofOfWorkSolver.Solve(signIn))], Passport);
        wizard.Errors.ShouldBe(["Complete the security check and try again."]);
        (await app.InDbAsync(db => db.Set<User>().AnyAsync(u => u.Email == "pia@acme.test", Ct))).ShouldBeFalse();

        // the expired page's fresh puzzle, from the same handler auth.js asks
        var fresh = await browser.GetFromJsonAsync<ProofOfWorkChallenge>("/Account/Register?handler=Challenge", Ct);
        fresh!.Salt.ShouldEndWith("&action=register&");
        await wizard.SubmitAsync([("pow-captcha-response", ProofOfWorkSolver.Solve(fresh))], Passport);
        wizard.Html.ShouldContain("Check your inbox to confirm your email address.");
        (await app.InDbAsync(db => db.Set<User>().AnyAsync(u => u.Email == "pia@acme.test", Ct))).ShouldBeTrue();
        app.CaptchaHttp.Requests.ShouldBeEmpty();
        var refused = (await app.InDbAsync(db => db.Set<SecurityEvent>().Where(e => e.Reason == SecurityReasons.CaptchaFailed).ToListAsync(Ct))).ShouldHaveSingleItem();
        refused.Details!.ShouldContain(CaptchaFailures.WrongAction);
    }

    [Fact]
    public async Task Fail_open_lets_a_registration_pass_while_the_provider_is_down_and_logs_it_as_a_passed_registration()
    {
        await Captchas.UseAsync(app, _setup, CaptchaSettings.Registration, CaptchaProviderType.Turnstile);
        await Captchas.SetAsync(app, CaptchaSettings.FailOpen, "true");
        app.CaptchaHttp.Respond = () => new HttpResponseMessage(System.Net.HttpStatusCode.ServiceUnavailable);
        var wizard = await new RegistrationWizard(app.Browser()).FillAsync("ole@acme.test");

        await wizard.SubmitAsync([("cf-turnstile-response", "solved")], Passport);

        wizard.Html.ShouldContain("Check your inbox to confirm your email address.");
        (await app.InDbAsync(db => db.Set<User>().AnyAsync(u => u.Email == "ole@acme.test", Ct))).ShouldBeTrue();
        // as SecurityActions.Registration describes it: the pass is a row of its own with Succeeded true
        var passed = (await app.InDbAsync(db => db.Set<SecurityEvent>().Where(e => e.Action == SecurityActions.Registration).ToListAsync(Ct))).ShouldHaveSingleItem();
        (passed.Succeeded, passed.Reason).ShouldBe((true, SecurityReasons.CaptchaFailed));
        passed.Details!.ShouldContain("\"failOpen\":true");
        passed.Details!.ShouldContain(CaptchaFailures.Unavailable);
    }

    [Fact]
    public async Task The_registration_uses_the_system_tenant_s_own_captcha_choice()
    {
        var id = (await OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId,
            new Coworkee.Account.Captcha.SaveCaptchaProvider(null, new CaptchaProviderRequest("Own", CaptchaProviderType.Turnstile, Captchas.SiteKey, Captchas.Secret)))).Value;
        await app.InDbAsync(db =>
        {
            db.Add(new Coworkee.Settings.SettingValue { Name = CaptchaSettings.Registration, Scope = SettingScope.Tenant, ScopeKey = _setup.TenantId, Value = id.ToString() });
            return db.SaveChangesAsync(Ct);
        });
        await app.App.Services.GetRequiredService<HybridCache>().RemoveByTagAsync("coworkee:settings", Ct);

        var wizard = await new RegistrationWizard(app.Browser()).FillAsync("nia@acme.test");

        wizard.Html.ShouldContain("data-captcha=\"Turnstile\"");
        (await app.Browser().GetStringAsync("/Account/Login", Ct)).ShouldNotContain("data-captcha");
    }

    [Fact]
    public async Task An_external_sign_up_completes_without_the_captcha()
    {
        await Captchas.UseAsync(app, _setup, CaptchaSettings.Registration, CaptchaProviderType.Turnstile);
        await app.SetSettingAsync(AccountSettings.RegistrationRequiresActivation, "false");
        await app.App.Services.GetRequiredService<HybridCache>().RemoveByTagAsync("coworkee:settings", Ct);
        using var browser = app.Browser();
        (await browser.GetAsync("/test/external?sub=kc-captcha&email=otto@acme.test", Ct)).EnsureSuccessStatusCode();
        using var callback = await browser.GetAsync("/Account/ExternalLogin?handler=Callback&returnUrl=%2Fhome", Ct);
        var wizard = await new RegistrationWizard(browser).StartAsync(callback.Headers.Location!.OriginalString);
        await wizard.NextAsync(("Input.FirstName", "Otto"), ("Input.LastName", "Org"), ("Input.Street", "Main 1"), ("Input.ZipCode", "12345"),
            ("Input.City", "Town"), ("Input.Country", "Germany"));
        wizard.Html.ShouldNotContain("data-captcha");

        await wizard.SubmitAsync(Passport);

        (wizard.Status, wizard.Location).ShouldBe((System.Net.HttpStatusCode.Redirect, "/home"));
        app.CaptchaHttp.Requests.ShouldBeEmpty();
    }
}
