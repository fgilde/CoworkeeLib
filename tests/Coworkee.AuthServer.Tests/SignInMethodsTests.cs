using System.Net;
using System.Text.RegularExpressions;
using Coworkee.Account;
using Coworkee.Contracts.Configuration;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.AuthServer.Tests;

public sealed partial class SignInMethodsTests(AuthApp app) : IAsyncLifetime
{
    private const string PasswordForm = "data-sign-in=\"password\"";

    // the sign-in page of master (39d7c1d6) for /Account/Login?returnUrl=%2Fhome, antiforgery tokens replaced by TOKEN
    private const string MasterExternalForm = """
          <form method="post" class="external" action="/Account/Login?returnUrl=%2Fhome&amp;handler=External">
              <button type="submit" name="provider" value="keycloak" data-provider="keycloak">Sign in with Keycloak</button>
              <button type="submit" name="provider" value="trusted" data-provider="trusted">Sign in with trusted</button>
          <input name="__RequestVerificationToken" type="hidden" value="TOKEN" /></form>
        """;

    private const string MasterDivider = """
          <p class="divider">or with your password</p>
        """;

    private const string MasterPasswordForm = """
        <form method="post" data-sign-in="password">
          <label for="email">Email or user name</label>
          <input id="email" type="text" autocomplete="username webauthn" required autofocus data-val="true" data-val-required="The Email field is required." name="Input.Email" value="" />
          <label for="password">Password</label>
          <input id="password" type="password" autocomplete="current-password" required data-val="true" data-val-required="The Password field is required." name="Input.Password" />
          <label class="check"><input type="checkbox" data-val="true" data-val-required="The RememberMe field is required." id="Input_RememberMe" name="Input.RememberMe" value="true" /> Stay signed in</label>
          <button type="submit">Sign in</button>
          <div class="links">
            <a href="/Account/ForgotPassword">Forgot password?</a>
          </div>
        <input name="__RequestVerificationToken" type="hidden" value="TOKEN" /><input name="Input.RememberMe" type="hidden" value="false" /></form>
        """;

    private const string MasterPasskeyForm = """
          <form method="post" class="passkey" data-passkey="sign-in" data-options="/Account/Login?handler=PasskeyOptions" hidden action="/Account/Login?returnUrl=%2Fhome&amp;handler=Passkey">
            <input type="hidden" name="credential" />
            <button type="button" class="secondary"><svg viewBox="0 0 24 24" aria-hidden="true"><path d="M9 11a4 4 0 1 1 0-8 4 4 0 0 1 0 8Zm-7 9v-1.5C2 15.5 5.1 13 9 13c1.2 0 2.3.2 3.3.6A5.9 5.9 0 0 0 11 17.4V20H2Zm16.5-9a3.5 3.5 0 0 1 1 6.86V19l-1 1-1-1v-1l.75-.75-.75-.75v-.64A3.5 3.5 0 0 1 18.5 11Zm0 2a1 1 0 1 0 0 2 1 1 0 0 0 0-2Z"/></svg>
        Sign in with a passkey</button>
            <p class="error" role="alert" hidden></p>
          <input name="__RequestVerificationToken" type="hidden" value="TOKEN" /></form>
        """;

    public async ValueTask InitializeAsync() => await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(null)]
    [InlineData("Both")]
    [InlineData("External")]
    [InlineData("Internal")]
    public async Task Upgrading_changes_nothing_on_the_sign_in_page(string? loginMode)
    {
        if (loginMode is not null)
        {
            await app.SetSettingAsync(AuthSettings.LoginMode, loginMode);
        }

        var page = await app.Browser().GetStringAsync("/Account/Login?returnUrl=%2Fhome", Ct);

        string[] parts = loginMode switch
        {
            "External" => [MasterExternalForm],
            "Internal" => [MasterPasswordForm, MasterPasskeyForm],
            _ => [MasterExternalForm, MasterDivider, MasterPasswordForm, MasterPasskeyForm],
        };
        Forms(page).ShouldBe(string.Join('\n', parts).Replace("\r\n", "\n", StringComparison.Ordinal) + "\n");
    }

    [Fact]
    public async Task A_selection_shows_only_its_buttons_and_refuses_the_others()
    {
        await app.SetSettingAsync(AuthSettings.SignInMethods, "password,trusted");
        using var browser = app.Browser();

        var page = await browser.GetStringAsync("/Account/Login", Ct);

        page.ShouldContain("data-provider=\"trusted\"");
        page.ShouldNotContain("data-provider=\"keycloak\"");
        page.ShouldContain(PasswordForm);
        page.ShouldContain("class=\"divider\"");
        (await PostAsync(browser, "/Account/Login?handler=External", page, new() { ["provider"] = "keycloak" })).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var challenge = await PostAsync(browser, "/Account/Login?handler=External", page, new() { ["provider"] = "TRUSTED" });
        challenge.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        challenge.Headers.Location!.Host.ShouldBe("trusted.test");
    }

    [Fact]
    public async Task Password_off_closes_the_form_registration_and_passkeys()
    {
        await app.SetSettingAsync(AccountSettings.AllowRegistration, "true");
        await app.SetSettingAsync(AuthSettings.SignInMethods, "keycloak");
        using var browser = app.Browser();

        var page = await browser.GetStringAsync("/Account/Login", Ct);

        page.ShouldContain("data-provider=\"keycloak\"");
        page.ShouldNotContain("data-provider=\"trusted\"");
        page.ShouldNotContain(PasswordForm);
        page.ShouldNotContain("data-passkey");
        page.ShouldNotContain("class=\"divider\"");
        (await browser.GetAsync("/Account/Register", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await PostAsync(browser, "/Account/Login?handler=PasskeyOptions", page, [])).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await PostAsync(browser, "/Account/Login", page, new() { ["Input.Email"] = "admin@acme.test", ["Input.Password"] = "Admin#12345" })).StatusCode
            .ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_stored_login_mode_still_counts_until_methods_are_saved()
    {
        await app.SetSettingAsync(AuthSettings.LoginMode, "External");

        var page = await app.Browser().GetStringAsync("/Account/Login", Ct);
        page.ShouldNotContain(PasswordForm);
        page.ShouldContain("data-provider=\"keycloak\"");

        await app.SetSettingAsync(AuthSettings.SignInMethods, "");

        page = await app.Browser().GetStringAsync("/Account/Login", Ct);
        page.ShouldContain(PasswordForm);
        page.ShouldContain("data-provider=\"keycloak\"");
        page.ShouldContain("data-provider=\"trusted\"");
    }

    [Fact]
    public async Task A_selection_of_vanished_providers_falls_back_to_the_password()
    {
        await app.SetSettingAsync(AuthSettings.SignInMethods, "gone");

        var page = await app.Browser().GetStringAsync("/Account/Login", Ct);

        page.ShouldContain(PasswordForm);
        page.ShouldNotContain("data-provider=");
        app.Warnings.Messages.ShouldContain(m => m.Contains("gone", StringComparison.Ordinal) && m.Contains("password", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_external_callback_refuses_a_provider_that_is_not_offered()
    {
        using var browser = app.Browser();
        (await browser.GetAsync("/test/external?sub=kc-30&email=admin@acme.test", Ct)).EnsureSuccessStatusCode();
        await app.SetSettingAsync(AuthSettings.SignInMethods, "password,trusted");

        using var callback = await browser.GetAsync("/Account/ExternalLogin?handler=Callback&returnUrl=%2Fhome", Ct);

        callback.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await browser.GetAsync("/Account/Manage/ChangePassword", Ct)).StatusCode.ShouldBe(HttpStatusCode.Redirect);
        // the external cookie is gone: offering the provider again does not finish the old flow
        await app.SetSettingAsync(AuthSettings.SignInMethods, "");
        using var again = await browser.GetAsync("/Account/ExternalLogin?handler=Callback&returnUrl=%2Fhome", Ct);
        again.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await again.Content.ReadAsStringAsync(Ct)).ShouldContain("did not confirm the sign-in");
    }

    [Fact]
    public async Task The_completion_step_refuses_a_provider_that_is_not_offered_without_touching_the_accounts()
    {
        await app.SetSettingAsync(AccountSettings.AllowRegistration, "true");
        using var browser = app.Browser();
        (await browser.GetAsync("/test/external?sub=kc-31&email=admin@acme.test", Ct)).EnsureSuccessStatusCode();
        await app.SetSettingAsync(AuthSettings.SignInMethods, "password,trusted");

        using var completion = await browser.GetAsync("/Account/Register?handler=External&returnUrl=%2Fhome", Ct);

        completion.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await app.InDbAsync(db => db.Set<Microsoft.AspNetCore.Identity.IdentityUserLogin<Guid>>().AnyAsync(l => l.ProviderKey == "kc-31", Ct))).ShouldBeFalse();
        (await browser.GetStringAsync("/test/has-external", Ct)).ShouldBe("false");
    }

    [Fact]
    public async Task The_completion_step_refuses_a_provider_switched_off_while_the_visitor_fills_it_in()
    {
        await app.SetSettingAsync(AccountSettings.AllowRegistration, "true");
        using var browser = app.Browser();
        (await browser.GetAsync("/test/external?sub=kc-32&email=nina@acme.test&given=Nina", Ct)).EnsureSuccessStatusCode();
        using var callback = await browser.GetAsync("/Account/ExternalLogin?handler=Callback&returnUrl=%2Fhome", Ct);
        var wizard = await new RegistrationWizard(browser).StartAsync(callback.Headers.Location!.OriginalString);
        wizard.Step.ShouldBe("profile");
        await app.SetSettingAsync(AuthSettings.SignInMethods, "password,trusted");

        await wizard.NextAsync(("Input.FirstName", "Nina"), ("Input.LastName", "Kim"), ("Input.Street", "Main 1"), ("Input.ZipCode", "12345"),
            ("Input.City", "Town"), ("Input.Country", "Germany"));

        wizard.Status.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Skipping_redirects_only_a_plain_get_with_one_external_method()
    {
        await app.SetSettingAsync(AuthSettings.SignInMethods, "keycloak");
        await app.SetSettingAsync(AuthSettings.SkipToSingleProvider, "true");
        using var browser = app.Browser();

        using var direct = await browser.GetAsync("/Account/Login?returnUrl=%2F", Ct);
        direct.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        direct.Headers.Location!.Host.ShouldBe("keycloak.test");

        using var preview = new HttpRequestMessage(HttpMethod.Get, "/Account/Preview?design=%7B%7D");
        preview.Headers.Add("Sec-Fetch-Dest", "iframe");
        (await browser.SendAsync(preview, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await browser.GetAsync("/Account/Login?returnUrl=%2F&direct=0", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        // a failed round trip offers the way back without the redirect
        var failed = await browser.GetStringAsync("/Account/ExternalLogin?handler=Callback&returnUrl=%2F&remoteError=denied", Ct);
        Back().Match(failed).Groups[1].Value.ShouldBe("/Account/Login?returnUrl=%2F&amp;direct=0");
        (await browser.GetAsync("/Account/Login?returnUrl=%2F&direct=0", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        await app.SetSettingAsync(AuthSettings.SignInMethods, "keycloak,trusted");
        (await browser.GetAsync("/Account/Login?returnUrl=%2F", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        await app.SetSettingAsync(AuthSettings.SignInMethods, "password,keycloak");
        (await browser.GetAsync("/Account/Login?returnUrl=%2F", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_locked_user_ends_on_the_error_page_instead_of_going_round_in_circles()
    {
        await app.SetSettingAsync(AuthSettings.SignInMethods, "keycloak");
        await app.SetSettingAsync(AuthSettings.SkipToSingleProvider, "true");
        await app.InDbAsync(async db =>
        {
            var admin = await db.Set<Coworkee.Identity.Domain.User>().SingleAsync(u => u.Email == "admin@acme.test", Ct);
            admin.LockoutEnabled = true;
            admin.LockoutEnd = DateTimeOffset.UtcNow.AddYears(1);
            return await db.SaveChangesAsync(Ct);
        });
        using var browser = app.Browser();
        (await browser.GetAsync("/test/external?sub=kc-50&email=admin@acme.test", Ct)).EnsureSuccessStatusCode();

        using var callback = await browser.GetAsync("/Account/ExternalLogin?handler=Callback&returnUrl=%2Fhome", Ct);

        callback.StatusCode.ShouldBe(HttpStatusCode.OK);
        var page = await callback.Content.ReadAsStringAsync(Ct);
        page.ShouldContain("This account is locked. Please contact an administrator.");
        Back().Match(page).Groups[1].Value.ShouldBe("/Account/Login?returnUrl=%2Fhome&amp;direct=0");
        (await browser.GetAsync("/Account/Manage/ChangePassword", Ct)).StatusCode.ShouldBe(HttpStatusCode.Redirect);
        (await browser.GetAsync("/Account/Login?returnUrl=%2Fhome&direct=0", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var signIns = await app.InDbAsync(db => db.Set<Coworkee.Infrastructure.Auditing.SecurityEvent>().AsNoTracking()
            .Where(e => e.Action == Coworkee.Contracts.Auditing.SecurityActions.SignIn).ToListAsync(Ct));
        signIns.ShouldNotContain(e => e.Succeeded);
        signIns.ShouldContain(e => !e.Succeeded && e.Reason == "LockedOut");
    }

    [Fact]
    public async Task Skipping_is_off_by_default()
    {
        await app.SetSettingAsync(AuthSettings.SignInMethods, "keycloak");

        (await app.Browser().GetAsync("/Account/Login?returnUrl=%2F", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    // the part of the page the sign-in methods render: from after the heading to the end of the main element
    private static string Forms(string page)
    {
        var html = Token().Replace(page.Replace("\r\n", "\n", StringComparison.Ordinal), "value=\"TOKEN\"");
        var start = html.IndexOf("</h1>\n", StringComparison.Ordinal) + "</h1>\n".Length;
        return html[start..html.IndexOf("\n    </main>", StringComparison.Ordinal)];
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient browser, string url, string page, Dictionary<string, string> fields)
    {
        fields["__RequestVerificationToken"] = Antiforgery().Match(page).Groups[1].Value;
        return browser.PostAsync(url, new FormUrlEncodedContent(fields), Ct);
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex Antiforgery();

    [GeneratedRegex("(?<=name=\"__RequestVerificationToken\" type=\"hidden\" )value=\"[^\"]+\"")]
    private static partial Regex Token();

    [GeneratedRegex("<a href=\"([^\"]+)\">Back to sign in</a>")]
    private static partial Regex Back();
}
