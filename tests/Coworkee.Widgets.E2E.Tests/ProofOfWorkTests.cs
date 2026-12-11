using System.Net.Http.Json;
using Coworkee.Contracts.Captcha;
using Coworkee.Contracts.Settings;
using Coworkee.Contracts.Theming;
using Microsoft.Playwright;

namespace Coworkee.Widgets.E2E.Tests;

/// <summary>
/// The self-hosted proof of work solved by a real browser: in the sign-in page of the auth server (its worker file, auth.js waiting with the
/// submit), in the overlay of a web component on a foreign site (cw.js's blob worker, and its fallback on the page when the site's policy
/// forbids workers) and for a widget the app renders itself (cw-bus.js, the same cw-captcha.js). No network needed: nothing comes from a third party.
/// </summary>
public sealed class ProofOfWorkTests(E2EHost fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // CW_SCREENSHOTS names a folder: the sign-in tests leave the pictures of the docs there (website/docs/assets/screenshots)
    private static readonly string? Screenshots = Environment.GetEnvironmentVariable("CW_SCREENSHOTS");

    // signed in = the browser left the sign-in page; then the landing page's document (its scripts' errors count), not all of its requests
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
        await page.WaitForLoadStateAsync(LoadState.DOMContentLoaded);
        SignedInWithoutErrors(host);
    }

    private static void SignedInWithoutErrors(HostPage host) => host.Errors.ShouldBeEmpty();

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
        try
        {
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
        }
        finally
        {
            // also when an assertion failed: the held request must not outlive the test
            clicked.TrySetResult();
        }

        // solved, then sent by itself
        await page.WaitForURLAsync(url => !url.Contains("/Account/Login", StringComparison.OrdinalIgnoreCase), SignedIn);
        await page.WaitForLoadStateAsync(LoadState.DOMContentLoaded);
        SignedInWithoutErrors(host);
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
        await page.WaitForLoadStateAsync(LoadState.DOMContentLoaded);
        refreshes.ShouldBe(0);
        SignedInWithoutErrors(host);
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
        await page.WaitForLoadStateAsync(LoadState.DOMContentLoaded);
        refreshes.ShouldBe(1);
        SignedInWithoutErrors(host);
    }

    [Fact]
    public async Task A_check_that_fails_says_so_in_the_alert_with_the_next_step()
    {
        var auth = await fixture.AuthAsync();
        await auth.UseCaptchaAsync(CaptchaSettings.SignIn, new CaptchaProviderRequest("Own", CaptchaProviderType.ProofOfWork, "", Difficulty: 50_000));
        auth.UseLayout(SignInLayouts.Card);
        await using var host = await SignInPageAsync("light");
        var page = host.Page;
        // no worker file: the check cannot run
        await host.Context.RouteAsync("**/pow-worker.js*", route => route.FulfillAsync(new() { Status = 404 }));

        await page.GotoAsync(auth.Url + "/Account/Login?ui-culture=en");

        await page.Locator(".pow-captcha[data-state=failed]").WaitForAsync(new() { Timeout = 30_000 });
        (await page.Locator(".pow-captcha [role=alert]").TextContentAsync()).ShouldBe("The security check failed. Reload the page to try again.");
        (await page.Locator(".pow-captcha [role=status]").TextContentAsync()).ShouldBe("");
        await ShootAsync(page, "captcha-pow-failed-card-light");
        // what the test caused: the missing file and auth.js saying why the check failed
        host.Errors.Where(e => !e.Contains("404", StringComparison.Ordinal) && !e.StartsWith("auth.js: the security check failed.", StringComparison.Ordinal)).ShouldBeEmpty();
    }

    // salt + number around the SHA-256 block boundaries (55/56 and 119/120 bytes switch to one more block, 63/64 fill one), numbers of one to four digits
    public static TheoryData<int> SaltLengths => [55, 56, 63, 64, 119, 120];

    [Theory]
    [MemberData(nameof(SaltLengths))]
    public async Task The_browser_solvers_find_what_the_server_solver_finds(int saltLength)
    {
        fixture.RequireApp();
        var puzzles = new[] { 0L, 7L, 98L, 1_999L }.Select(number =>
        {
            var salt = new string('s', saltLength - 18) + "?expires=1&action="; // the tail is 18 characters
            var challenge = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(salt + number)));
            return new ProofOfWorkChallenge("SHA-256", challenge, 2_000, salt, "");
        }).ToList();
        // the server's solver, the oracle
        var expected = puzzles.Select(Coworkee.Testing.ProofOfWorkSolver.Find).ToArray();
        expected.ShouldBe([0L, 7L, 98L, 1_999L]);
        var args = puzzles.Select(p => new { challenge = p.Challenge, maxnumber = p.MaxNumber, salt = p.Salt }).ToArray();
        await using var worker = typeof(Coworkee.AuthServer.AuthAssets).Assembly.GetManifestResourceStream("Coworkee.AuthServer.Assets.pow-worker.js")!;
        var workerSource = await new StreamReader(worker).ReadToEndAsync(Ct);

        foreach (var page in new[] { "host.html", "host.html?workers=none" })
        {
            await using var host = await fixture.OpenAsync(fixture.Site(page));
            await host.ReadyAsync();
            // cw.js as the overlay runs it: its blob worker, on the page without workers in its own thread
            (await host.Page.EvaluateAsync<long?[]>("ps => Promise.all(ps.map(p => cw._solve(p)))", args)).ShouldBe(expected.Cast<long?>().ToArray(), page);
            if (page != "host.html") continue;
            // the auth server's worker file, run as a worker as auth.js does
            (await host.Page.EvaluateAsync<long?[]>("""
                ([source, ps]) => Promise.all(ps.map(p => new Promise((resolve, reject) => {
                  const worker = new Worker(URL.createObjectURL(new Blob([source], { type: 'text/javascript' })));
                  worker.onmessage = e => { worker.terminate(); resolve(e.data); };
                  worker.onerror = e => { worker.terminate(); reject(new Error(e.message)); };
                  worker.postMessage(p);
                })))
                """, new object[] { workerSource, args })).ShouldBe(expected.Cast<long?>().ToArray(), "pow-worker.js");
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_web_component_solves_the_puzzle_and_the_anonymous_form_takes_the_token_once(bool noWorkers)
    {
        await using var captcha = await WidgetCaptchaAsync();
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

    [Theory]
    [InlineData(false, "rgb(255, 255, 255)")]
    [InlineData(true, "rgb(30, 30, 30)")]
    public async Task A_widget_inside_the_app_solves_the_puzzle_in_a_worker_and_its_form_takes_the_token_once(bool dark, string dialog)
    {
        await using var captcha = await WidgetCaptchaAsync();
        // the app's own page: no cw.js, cw-bus.js as the CMS imports it, the API through the app's backend
        await using var host = await fixture.OpenAsync(fixture.Portal(dark ? "app.html?dark=1" : "app.html"));
        await host.Page.WaitForFunctionAsync("() => !!window.cw?._captcha && !!window.send", null, new() { Timeout = 30_000 });
        (await host.Page.EvaluateAsync<bool>("() => !document.querySelector('script[src*=\"cw.js\"]') && !cw.config")).ShouldBeTrue();

        await host.Page.Locator("#send").ClickAsync();
        // the loader's dialog in the app's texts and colors (dark: the app's dark background)
        await host.Page.Locator("[role=dialog] [role=status]").Filter(new() { HasText = "Geprüft" }).WaitForAsync(new() { Timeout = 30_000 });
        (await host.Page.Locator("[role=dialog]").GetAttributeAsync("aria-label")).ShouldBe("Sicherheitsprüfung");
        (await host.Page.EvaluateAsync<string>("() => getComputedStyle(document.querySelector('[role=dialog] > div')).backgroundColor")).ShouldBe(dialog);
        await host.Page.WaitForFunctionAsync("() => !!window.sent", null, new() { Timeout = 30_000 });

        (await host.Page.EvaluateAsync<string[]>("() => window.sent")).ShouldBe(["ProofOfWork", "true", "200", "400"]);
        // the solver ran in its blob worker, and nothing else came from elsewhere
        (await host.Page.EvaluateAsync<int>("() => window.workers")).ShouldBe(1);
        (await host.Page.Locator("[role=dialog]").CountAsync()).ShouldBe(0);
        host.FailedRequests.ShouldBeEmpty();
        // the replay's 400 is the browser's report of a failed request
        host.Errors.Where(e => !e.Contains("400", StringComparison.Ordinal)).ShouldBeEmpty();
    }

    // the self-hosted proof of work as the captcha of the web components, until disposed
    private async Task<IAsyncDisposable> WidgetCaptchaAsync()
    {
        fixture.RequireApp();
        var admin = fixture.Admin();
        var created = await admin.PostAsJsonAsync("api/v1/captcha/providers", new CaptchaProviderRequest("Own", CaptchaProviderType.ProofOfWork, "", Difficulty: 50_000), Ct);
        created.EnsureSuccessStatusCode();
        var id = await created.Content.ReadFromJsonAsync<Guid>(Ct);
        await SetAsync(id.ToString());
        return new Undo(async () =>
        {
            await SetAsync("");
            admin.Dispose();
        });

        async Task SetAsync(string value) =>
            (await admin.PutAsJsonAsync("api/v1/settings/global", new SetSettingsRequest(new Dictionary<string, string?> { [CaptchaSettings.Widgets] = value }), Ct))
            .EnsureSuccessStatusCode();
    }

    private sealed class Undo(Func<Task> undo) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync() => await undo();
    }
}
