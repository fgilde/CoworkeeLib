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

    // signed in = the browser left the sign-in page; the page it lands on need not finish loading
    private static readonly PageWaitForURLOptions SignedIn = new() { Timeout = 60_000, WaitUntil = WaitUntilState.Commit };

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

        await page.WaitForURLAsync(url => !url.Contains("/Account/Login", StringComparison.OrdinalIgnoreCase), SignedIn);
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
        await auth.UseCaptchaAsync(CaptchaSettings.SignIn, new CaptchaProviderRequest("Own", CaptchaProviderType.ProofOfWork, "", Difficulty: 50_000));
        auth.UseLayout(SignInLayouts.Poster);
        await using var host = await SignInPageAsync("light");
        var page = host.Page;
        // the worker file waits until the form was sent: the click certainly comes before the solution
        var clicked = new TaskCompletionSource();
        var workerAsked = false;
        await host.Context.RouteAsync("**/pow-worker.js*", async route =>
        {
            workerAsked = true;
            await clicked.Task;
            await route.ContinueAsync();
        });
        await page.GotoAsync(auth.Url + "/Account/Login?ui-culture=de");
        (await page.Locator(".pow-captcha [role=status]").TextContentAsync()).ShouldBe("Wird geprüft…");
        await page.Locator("input[name='Input.Email']").FillAsync(E2EAuth.Email);
        await page.Locator("input[name='Input.Password']").FillAsync(E2EAuth.Password);
        await ShootAsync(page, "captcha-pow-verifying-poster-light-de");

        await page.Locator("form button[type=submit]").First.ClickAsync();
        await page.WaitForTimeoutAsync(500);
        page.Url.ShouldContain("/Account/Login");
        (await page.Locator(".pow-captcha[data-state=verifying]").CountAsync()).ShouldBe(1);
        workerAsked.ShouldBeTrue();
        clicked.SetResult();

        // solved, then sent by itself
        await page.WaitForURLAsync(url => !url.Contains("/Account/Login", StringComparison.OrdinalIgnoreCase), SignedIn);
        host.Errors.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(2)]
    [InlineData(-2)]
    public async Task A_device_clock_hours_off_neither_refreshes_the_puzzle_nor_holds_the_form(int hours)
    {
        var auth = await fixture.AuthAsync();
        await auth.UseCaptchaAsync(CaptchaSettings.SignIn, new CaptchaProviderRequest("Own", CaptchaProviderType.ProofOfWork, "", Difficulty: 50_000));
        auth.UseLayout(SignInLayouts.Card);
        await using var host = await SignInPageAsync("light");
        var page = host.Page;
        // the device's Date is off; performance.now (the page's own time) is not
        await page.AddInitScriptAsync($$"""
            (() => {
              const offset = {{hours * 3_600_000}}, RealDate = Date;
              Date = class extends RealDate {
                constructor(...a) { super(...(a.length ? a : [RealDate.now() + offset])); }
                static now() { return RealDate.now() + offset; }
              };
            })();
            """);
        var refreshes = 0;
        page.Request += (_, request) => refreshes += request.Url.Contains("handler=Challenge", StringComparison.OrdinalIgnoreCase) ? 1 : 0;

        await page.GotoAsync(auth.Url + "/Account/Login?ui-culture=en");
        (await page.EvaluateAsync<double>("() => Date.now() - performance.timeOrigin - performance.now()")).ShouldBe(hours * 3_600_000d, 5_000);
        await page.Locator(".pow-captcha[data-state=verified]").WaitForAsync(new() { Timeout = 30_000 });
        await page.Locator("input[name='Input.Email']").FillAsync(E2EAuth.Email);
        await page.Locator("input[name='Input.Password']").FillAsync(E2EAuth.Password);
        await page.Locator("form button[type=submit]").First.ClickAsync();

        await page.WaitForURLAsync(url => !url.Contains("/Account/Login", StringComparison.OrdinalIgnoreCase), SignedIn);
        refreshes.ShouldBe(0);
        host.Errors.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_page_left_open_past_the_puzzle_gets_one_fresh_puzzle_by_its_own_time_and_signs_in()
    {
        var auth = await fixture.AuthAsync();
        await auth.UseCaptchaAsync(CaptchaSettings.SignIn, new CaptchaProviderRequest("Own", CaptchaProviderType.ProofOfWork, "", Difficulty: 50_000));
        auth.UseLayout(SignInLayouts.Card);
        await using var host = await SignInPageAsync("light");
        var page = host.Page;
        await page.Clock.InstallAsync();
        var refreshes = 0;
        page.Request += (_, request) => refreshes += request.Url.Contains("handler=Challenge", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        await page.GotoAsync(auth.Url + "/Account/Login?ui-culture=en");
        await page.Locator(".pow-captcha[data-state=verified]").WaitForAsync(new() { Timeout = 30_000 });
        await page.Locator("input[name='Input.Email']").FillAsync(E2EAuth.Email);
        await page.Locator("input[name='Input.Password']").FillAsync(E2EAuth.Password);

        // nine and a half minutes later by the page's time: stale a minute before the server's ten
        await page.Clock.FastForwardAsync("09:30");
        await page.Locator("form button[type=submit]").First.ClickAsync();

        await page.WaitForURLAsync(url => !url.Contains("/Account/Login", StringComparison.OrdinalIgnoreCase), SignedIn);
        refreshes.ShouldBe(1);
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
            // a styled customer page with an anonymous form; ?workers=none: its policy forbids workers
            await using var host = await fixture.OpenAsync(fixture.Site(noWorkers ? "shop.html?workers=none" : "shop.html"));
            await host.Page.WaitForFunctionAsync("() => !!window.cw?._captcha", null, new() { Timeout = 30_000 });

            await host.Page.Locator("#quote button[type=submit]").ClickAsync();
            // the overlay shows its progress, then the check
            await host.Page.Locator("[role=dialog] [role=status]").Filter(new() { HasText = "Verified" }).WaitForAsync(new() { Timeout = 30_000 });
            if (!noWorkers) await ShootAsync(host.Page, "captcha-pow-widget-light");
            await host.Page.WaitForFunctionAsync("() => !!window.sent", null, new() { Timeout = 30_000 });

            var r = await host.Page.EvaluateAsync<string[]>("() => window.sent");
            (r[0], r[1], r[2]).ShouldBe(("ProofOfWork", "", "true"));
            r[3].ShouldBe("200");
            r[4].ShouldBe("400");
            (await host.Page.Locator("[role=dialog]").CountAsync()).ShouldBe(0);
            // no script of a third party, nothing but the API
            host.FailedRequests.ShouldBeEmpty();
            // without workers the browser reports the refused blob worker: proof that cw.js solved on the page; with them no such report
            var refusedWorker = host.Errors.Where(e => e.Contains("worker-src", StringComparison.Ordinal)).ToList();
            if (noWorkers) refusedWorker.ShouldNotBeEmpty();
            else refusedWorker.ShouldBeEmpty();
            // the replay's 400 is the browser's report of a failed request
            host.Errors.Except(refusedWorker).Where(e => !e.Contains("400", StringComparison.Ordinal)).ShouldBeEmpty();
        }
        finally
        {
            (await admin.PutAsJsonAsync("api/v1/settings/global", new SetSettingsRequest(new Dictionary<string, string?> { [CaptchaSettings.Widgets] = "" }), Ct))
                .EnsureSuccessStatusCode();
        }
    }
}
