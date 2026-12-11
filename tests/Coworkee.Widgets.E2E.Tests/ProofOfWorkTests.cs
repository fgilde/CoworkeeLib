using System.Net.Http.Json;
using Coworkee.Contracts.Captcha;
using Coworkee.Contracts.Settings;
using Coworkee.Contracts.Theming;
using Microsoft.Playwright;

namespace Coworkee.Widgets.E2E.Tests;

/// <summary>
/// The self-hosted proof of work solved by a real browser: in the sign-in page of the auth server (its worker file, auth.js waiting with the
/// submit) and in the overlay of a web component on a foreign site (cw.js's blob worker, and its fallback on the page when the site's policy
/// forbids workers). No network needed: nothing comes from a third party.
/// </summary>
public sealed class ProofOfWorkTests(E2EHost fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // CW_SCREENSHOTS names a folder: the sign-in tests leave the pictures of the docs there (website/docs/assets/screenshots)
    private static readonly string? Screenshots = Environment.GetEnvironmentVariable("CW_SCREENSHOTS");

    [Theory]
    [InlineData(SignInLayouts.Card, "light", "en", "Verified")]
    [InlineData(SignInLayouts.Split, "dark", "en", "Verified")]
    [InlineData(SignInLayouts.Split, "dark", "de", "Geprüft")]
    public async Task The_sign_in_solves_the_puzzle_in_the_browser_and_signs_in(string layout, string mode, string culture, string verified)
    {
        var auth = await fixture.AuthAsync();
        await auth.UseCaptchaAsync(CaptchaSettings.SignIn, new CaptchaProviderRequest("Own", CaptchaProviderType.ProofOfWork, "", Difficulty: 50_000));
        auth.UseLayout(layout);
        await using var host = await SignInPageAsync(mode);
        var page = host.Page;

        await page.GotoAsync($"{auth.Url}/Account/Login?ui-culture={culture}");
        var widget = page.Locator(".pow-captcha");
        // the worker comes from the auth server's own files, script-src 'self' allows it
        await page.Locator(".pow-captcha[data-state=verified]").WaitForAsync(new() { Timeout = 30_000 });
        (await widget.Locator("[role=status]").TextContentAsync()).ShouldBe(verified);
        (await page.InputValueAsync("input[name=pow-captcha-response]")).ShouldNotBeNullOrEmpty();
        await page.Locator("input[name='Input.Email']").FillAsync(E2EAuth.Email);
        await page.Locator("input[name='Input.Password']").FillAsync(E2EAuth.Password);
        await ShootAsync(page, $"captcha-pow-signin-{layout.ToLowerInvariant()}-{mode}{(culture == "en" ? "" : "-" + culture)}");

        await page.Locator("form button[type=submit]").First.ClickAsync();

        await page.WaitForURLAsync(url => !url.Contains("/Account/Login", StringComparison.OrdinalIgnoreCase), new() { Timeout = 30_000 });
        host.Errors.ShouldBeEmpty();
    }

    // the size of the docs' other sign-in pictures; a virtual authenticator, so the passkey autofill of the page waits instead of failing headless
    private async Task<HostPage> SignInPageAsync(string mode)
    {
        var context = await fixture.Browser.NewContextAsync(new()
        {
            ServiceWorkers = ServiceWorkerPolicy.Block,
            ColorScheme = mode == "dark" ? ColorScheme.Dark : ColorScheme.Light,
            ViewportSize = new() { Width = 1400, Height = 900 },
        });
        var page = await context.NewPageAsync();
        var cdp = await context.NewCDPSessionAsync(page);
        await cdp.SendAsync("WebAuthn.enable");
        await cdp.SendAsync("WebAuthn.addVirtualAuthenticator", new Dictionary<string, object>
        {
            ["options"] = new Dictionary<string, object> { ["protocol"] = "ctap2", ["transport"] = "internal", ["hasResidentKey"] = true, ["hasUserVerification"] = true, ["isUserVerified"] = true },
        });
        return new HostPage(context, page);
    }

    private static async Task ShootAsync(IPage page, string name)
    {
        if (Screenshots is not { Length: > 0 }) return;
        await page.ScreenshotAsync(new() { Path = Path.Combine(Screenshots, name + ".png"), Animations = ScreenshotAnimations.Disabled });
    }

    [Fact]
    public async Task A_submit_before_the_puzzle_is_solved_waits_for_it()
    {
        var auth = await fixture.AuthAsync();
        // a puzzle that takes a moment: the click comes first
        await auth.UseCaptchaAsync(CaptchaSettings.SignIn, new CaptchaProviderRequest("Slow", CaptchaProviderType.ProofOfWork, "", Difficulty: 3_000_000));
        auth.UseLayout(SignInLayouts.Poster);
        await using var host = await SignInPageAsync("light");
        var page = host.Page;
        await page.GotoAsync(auth.Url + "/Account/Login?ui-culture=de");
        (await page.Locator(".pow-captcha [role=status]").TextContentAsync()).ShouldBe("Wird geprüft…");
        await page.Locator("input[name='Input.Email']").FillAsync(E2EAuth.Email);
        await page.Locator("input[name='Input.Password']").FillAsync(E2EAuth.Password);
        if (await page.Locator(".pow-captcha[data-state=verifying]").CountAsync() == 1) await ShootAsync(page, "captcha-pow-verifying-poster-light-de");

        await page.Locator("form button[type=submit]").First.ClickAsync();

        await page.WaitForURLAsync(url => !url.Contains("/Account/Login", StringComparison.OrdinalIgnoreCase), new() { Timeout = 60_000 });
        host.Errors.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_web_component_solves_the_puzzle_and_the_anonymous_form_takes_the_token_once(bool noWorkers)
    {
        fixture.RequireApp();
        using var admin = fixture.Admin();
        var created = await admin.PostAsJsonAsync("api/v1/captcha/providers", new CaptchaProviderRequest("Own", CaptchaProviderType.ProofOfWork, "", Difficulty: 50_000), Ct);
        created.EnsureSuccessStatusCode();
        var id = await created.Content.ReadFromJsonAsync<Guid>(Ct);
        (await admin.PutAsJsonAsync("api/v1/settings/global", new SetSettingsRequest(new Dictionary<string, string?> { [CaptchaSettings.Widgets] = id.ToString() }), Ct))
            .EnsureSuccessStatusCode();
        try
        {
            await using var host = await fixture.OpenAsync(fixture.Site(noWorkers ? "host.html?workers=none" : "host.html"));
            await host.ReadyAsync();

            var result = host.Page.EvaluateAsync<string[]>("""
                async api => {
                  const c = await (await fetch(api + 'api/v1/widgets/captcha')).json();
                  const token = await cw._captcha(c, 'Cancel', 'Security check', 'Verifying…', 'Verified');
                  const send = () => fetch(api + 'test/captcha', { method: 'POST', headers: { 'X-Captcha-Token': token } }).then(r => String(r.status));
                  return [c.type, c.scriptUrl, String(!!token), await send(), await send()];
                }
                """, fixture.Api);
            // the overlay shows its progress, then the check
            await host.Page.Locator("[role=dialog] [role=status]").Filter(new() { HasText = "Verified" }).WaitForAsync(new() { Timeout = 30_000 });
            if (!noWorkers) await ShootAsync(host.Page, "captcha-pow-widget-light");

            var (type, script, token, first, replayed) = await result.WaitAsync(TimeSpan.FromSeconds(30), Ct) is var r ? (r[0], r[1], r[2], r[3], r[4]) : default;
            (type, script, token).ShouldBe(("ProofOfWork", "", "true"));
            first.ShouldBe("200");
            replayed.ShouldBe("400");
            (await host.Page.Locator("[role=dialog]").CountAsync()).ShouldBe(0);
            // no script of a third party, nothing but the API
            host.FailedRequests.ShouldBeEmpty();
            // the page's policy refuses the blob worker (a console report of the browser); cw.js solves on the page instead
            host.Errors.Where(e => !(noWorkers && e.Contains("worker", StringComparison.OrdinalIgnoreCase)) && !e.Contains("400", StringComparison.Ordinal)).ShouldBeEmpty();
        }
        finally
        {
            (await admin.PutAsJsonAsync("api/v1/settings/global", new SetSettingsRequest(new Dictionary<string, string?> { [CaptchaSettings.Widgets] = "" }), Ct))
                .EnsureSuccessStatusCode();
        }
    }
}
