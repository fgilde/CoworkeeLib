using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Coworkee.Widgets.E2E.Tests;

/// <summary>The loader on a customer's page of another origin: boot, attributes, properties, events between widgets and the page, popovers.</summary>
public sealed class LoaderTests(E2EHost fixture)
{
    private static async Task<string[]> TextsAsync(ILocator items) => [.. (await items.AllInnerTextsAsync()).Select(s => s.Trim())];

    private static async Task PickAsync(IPage page, string category)
    {
        await page.Locator("#picker .mud-select .mud-input-control").ClickAsync();
        await page.Locator(".mud-popover-open .mud-list-item", new() { HasText = category }).ClickAsync();
    }

    private async Task<HostPage> ReadyAsync(string url)
    {
        var host = await fixture.OpenAsync(url);
        await host.ReadyAsync();
        return host;
    }

    private static ConcurrentQueue<string> RuntimeFiles(HostPage host)
    {
        var files = new ConcurrentQueue<string>();
        host.Context.Request += (_, r) =>
        {
            if (r.Url.Contains("/widgets/_framework/", StringComparison.Ordinal) && Regex.IsMatch(r.Url, @"\.(wasm|dat)(\?|$)")) files.Enqueue(r.Url);
        };
        return files;
    }

    [Fact]
    public async Task Widgets_boot_cross_origin_with_one_script()
    {
        fixture.RequireApp();
        await using var host = await fixture.OpenAsync();
        var files = RuntimeFiles(host);
        await host.Page.GotoAsync(fixture.Site("host.html"));

        await host.Page.EvaluateAsync("() => cw.ready");
        await host.ReadyAsync();

        await Expect(host.Page.Locator("#list-g .cw-sample-list__item")).ToHaveCountAsync(9);
        // the table reads the tenant's notes with the page's key
        await Expect(host.Page.Locator("#table tr.cw-data-table__row")).ToHaveCountAsync(4);
        (await TextsAsync(host.Page.Locator("#table tr.cw-data-table__row"))).ShouldBe(["Alpha", "Bravo", "Charlie", "Delta"]);
        (await host.Page.EvaluateAsync<int>("() => document.querySelectorAll('script[src$=\"cw.js\"]').length")).ShouldBe(1);
        // a foreign site loads the runtime under its plain addresses, cached as the API serves them
        files.ShouldNotBeEmpty();
        files.ShouldAllBe(url => !url.Contains("cw-cors"));
        host.Errors.ShouldBeEmpty();
    }

    // status 0: the request fails on the network
    [Theory]
    [InlineData(@"/widgets/_framework/blazor\.webassembly\.js$", 0, "_framework/blazor.webassembly.js did not load", "blazor.webassembly.js")]
    [InlineData(@"/_content/MudBlazor/MudBlazor\.min\.js$", 0, "_content/MudBlazor/MudBlazor.min.js did not load", "MudBlazor.min.js")]
    [InlineData(@"/widgets/manifest\.json$", 500, "widgets/manifest.json (500) did not load", "manifest.json")]
    // a file of the runtime: downloaded again, then the runtime quits, and Blazor.start alone never settled
    [InlineData(@"/widgets/_framework/System\.Collections\.[a-z0-9]+\.wasm$", 0, "the .NET runtime stopped while it started", "System.Collections.")]
    public async Task A_boot_that_cannot_load_a_file_rejects_cw_ready_naming_it(string url, int status, string reason, string file)
    {
        fixture.RequireApp();
        await using var host = await fixture.OpenAsync();
        await host.Context.RouteAsync(new Regex(url), route => status == 0 ? route.AbortAsync() : route.FulfillAsync(new() { Status = status }));
        await host.Page.GotoAsync(fixture.Site("host.html"));

        (await host.Page.EvaluateAsync<string>("() => cw.ready.then(() => 'started', e => e.message)")).ShouldContain(reason);
        (await host.Page.EvaluateAsync<bool>("() => 'started' in cw.timings")).ShouldBeFalse();

        // the tests' wait ends at once with the reason, instead of sitting out its timeout without one
        var waited = System.Diagnostics.Stopwatch.StartNew();
        var failure = await Should.ThrowAsync<InvalidOperationException>(host.ReadyAsync());
        waited.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(10));
        failure.Message.ShouldContain(reason);
        failure.Message.ShouldContain(file);
    }

    // Chrome fails the requests it has queued with ERR_NETWORK_CHANGED when a network interface goes up or down (a VPN, Wi-Fi, a container)
    [Fact]
    public async Task A_runtime_file_whose_request_fails_once_is_downloaded_again()
    {
        fixture.RequireApp();
        await using var host = await fixture.OpenAsync();
        var requests = 0;
        await host.Context.RouteAsync(new Regex(@"/widgets/_framework/System\.Collections\.[a-z0-9]+\.wasm$"),
            route => Interlocked.Increment(ref requests) == 1 ? route.AbortAsync("connectionreset") : route.ContinueAsync());
        await host.Page.GotoAsync(fixture.Site("host.html"));

        await host.ReadyAsync();

        requests.ShouldBe(2);
        await Expect(host.Page.Locator("#list-g .cw-sample-list__item")).ToHaveCountAsync(9);
        // the one failed request, and nothing else
        host.FailedRequests.ShouldHaveSingleItem().ShouldContain("System.Collections.");
        host.Errors.ShouldAllBe(e => e.StartsWith("TypeError: Failed to fetch") || e.Contains("System.Collections."));
    }

    [Fact]
    public async Task Boolean_presence_attributes_and_json_attributes_work()
    {
        fixture.RequireApp();
        await using var host = await ReadyAsync(fixture.Site("host.html"));

        // <cw-sample-list dense columns='["name","price"]' sort="price">: sort is an enum, which Blazor gets as its number
        await Expect(host.Page.Locator("#dense .mud-list-item-dense").First).ToBeVisibleAsync();
        (await TextsAsync(host.Page.Locator("#dense .cw-sample-list__item")))[..3].ShouldBe(["Pea · 0.30", "Banana · 0.50", "Carrot · 0.80"]);
        (await host.Page.Locator("#list-g .mud-list-item-dense").CountAsync()).ShouldBe(0);

        await host.Page.EvaluateAsync("() => document.getElementById('list-g').setAttribute('sort', 'PRICE')");
        await Expect(host.Page.Locator("#list-g .cw-sample-list__item").First).ToHaveTextAsync("Pea");
        // an unknown name through the property is skipped like the attribute (Blazor would throw on it); a known one works
        await host.Page.EvaluateAsync("() => document.getElementById('list-g').sort = 'Bogus'");
        await host.Page.WaitForTimeoutAsync(300);
        await Expect(host.Page.Locator("#list-g .cw-sample-list__item").First).ToHaveTextAsync("Pea");
        await host.Page.EvaluateAsync("() => document.getElementById('list-g').sort = 'name'");
        await Expect(host.Page.Locator("#list-g .cw-sample-list__item").First).ToHaveTextAsync("Apple");
        await host.Page.EvaluateAsync("() => document.getElementById('dense').removeAttribute('dense')");
        await Expect(host.Page.Locator("#dense .mud-list-item-dense")).ToHaveCountAsync(0);
        host.Errors.ShouldBeEmpty();
    }

    [Fact]
    public async Task Late_tags_and_early_properties_render()
    {
        fixture.RequireApp();
        await using var host = await ReadyAsync(fixture.Site("host.html"));

        // pageSize = 2 was set on the element before the loader defined it
        await Expect(host.Page.Locator("#early .cw-sample-list__item")).ToHaveCountAsync(2);

        await Task.Delay(2000, TestContext.Current.CancellationToken);
        await host.Page.EvaluateAsync("""
            () => {
              const late = document.createElement('cw-sample-list');
              late.id = 'late';
              late.setAttribute('category', 'Dairy');
              late.sort = 'Price';
              document.getElementById('widgets').append(late);
            }
            """);

        await Expect(host.Page.Locator("#late .cw-sample-list__title")).ToHaveTextAsync("Dairy");
        (await TextsAsync(host.Page.Locator("#late .cw-sample-list__item"))).ShouldBe(["Milk", "Butter", "Cheese"]);
        host.Errors.ShouldBeEmpty();
    }

    [Fact]
    public async Task Live_updates_push_only_changed_parameters()
    {
        fixture.RequireApp();
        await using var host = await ReadyAsync(fixture.Site("host.html"));
        var items = host.Page.Locator("#list-g .cw-sample-list__item");

        await host.Page.EvaluateAsync("() => document.getElementById('list-g').setAttribute('page-size', '3')");
        await Expect(items).ToHaveCountAsync(3);
        await PickAsync(host.Page, "Fruit");
        await Expect(host.Page.Locator("#list-g .cw-sample-list__title")).ToHaveTextAsync("Fruit");

        await host.Page.EvaluateAsync("() => document.getElementById('list-g').setAttribute('page-size', '2')");

        await Expect(items).ToHaveCountAsync(2);
        // only page-size went to .NET: the category the picker set stays
        await Expect(host.Page.Locator("#list-g .cw-sample-list__title")).ToHaveTextAsync("Fruit");
        (await TextsAsync(items)).ShouldBe(["Apple", "Banana"]);
    }

    [Fact]
    public async Task Widgets_of_a_group_talk_and_the_host_hears_them()
    {
        fixture.RequireApp();
        await using var host = await ReadyAsync(fixture.Site("host.html"));
        await host.Page.EvaluateAsync("() => cw.on('category-selected', d => heard.push(['cw', d.category]), 'g')");

        await PickAsync(host.Page, "Dairy");

        await Expect(host.Page.Locator("#list-g .cw-sample-list__title")).ToHaveTextAsync("Dairy");
        await Expect(host.Page.Locator("#list-g .cw-sample-list__item")).ToHaveCountAsync(3);
        await Expect(host.Page.Locator("#list-h .cw-sample-list__title")).ToHaveTextAsync("All");
        (await host.Page.EvaluateAsync<string[][]>("() => heard")).ShouldBe([["dom", "picker", "Dairy"], ["cw", "Dairy"]], ignoreOrder: true);

        // the page drives a group the same way
        await host.Page.EvaluateAsync("() => cw.emit('category-selected', { category: 'Vegetables' }, 'h')");
        await Expect(host.Page.Locator("#list-h .cw-sample-list__title")).ToHaveTextAsync("Vegetables");
        await Expect(host.Page.Locator("#list-g .cw-sample-list__title")).ToHaveTextAsync("Dairy");
    }

    [Fact]
    public async Task Popovers_open_inside_the_overlay()
    {
        fixture.RequireApp();
        await using var host = await ReadyAsync(fixture.Site("host.html"));

        await host.Page.Locator("#list-g .cw-sample-list__menu button").ClickAsync();

        var popover = host.Page.Locator(".mud-popover-open", new() { HasText = "Refresh" });
        await Expect(popover).ToBeVisibleAsync();
        (await popover.EvaluateAsync<bool>("p => p.closest('.cw-root.cw-overlay') !== null")).ShouldBeTrue();
    }

    [Fact]
    public async Task A_second_loader_is_ignored()
    {
        fixture.RequireApp();
        await using var host = await ReadyAsync(fixture.Site("host.html"));
        var started = await host.Page.EvaluateAsync<double>("() => cw.timings.started");

        await host.Page.EvaluateAsync("""
            () => {
              const again = document.createElement('script');
              again.src = document.querySelector('script[src$="cw.js"]').src;
              document.head.append(again);
              return new Promise(r => again.onload = r);
            }
            """);
        await Task.Delay(1000, TestContext.Current.CancellationToken);

        (await host.Page.EvaluateAsync<double>("() => cw.timings.started")).ShouldBe(started);
        (await host.Page.EvaluateAsync<int>("() => document.querySelectorAll('script[src*=\"blazor.webassembly\"]').length")).ShouldBe(1);
        await Expect(host.Page.Locator("#list-g .cw-sample-list__item")).ToHaveCountAsync(9);
        host.Errors.ShouldBeEmpty();
    }

    [Fact]
    public async Task Malformed_json_attribute_shows_the_error_state()
    {
        fixture.RequireApp();
        await using var host = await ReadyAsync(fixture.Site("host.html"));

        await host.Page.EvaluateAsync("""
            () => {
              const bad = document.createElement('cw-sample-list');
              bad.id = 'bad';
              bad.setAttribute('columns', '{bad');
              document.getElementById('widgets').append(bad);
            }
            """);

        await Expect(host.Page.Locator("#bad")).ToHaveAttributeAsync("cw-error", "columns");
        await PickAsync(host.Page, "Fruit");
        await Expect(host.Page.Locator("#list-g .cw-sample-list__title")).ToHaveTextAsync("Fruit");
        await host.Page.EvaluateAsync("() => document.getElementById('bad').setAttribute('columns', '[\"category\"]')");
        await Expect(host.Page.Locator("#bad")).Not.ToHaveAttributeAsync("cw-error", "columns");
    }

    [Fact]
    public async Task Anonymous_widgets_boot_themed_and_translated_on_an_unlisted_origin()
    {
        fixture.RequireApp();
        using var api = new HttpClient { BaseAddress = new Uri(fixture.Api) };
        var boot = await api.GetFromJsonAsync<JsonElement>("api/v1/widgets/boot?culture=de&theme=light", TestContext.Current.CancellationToken);
        var primary = boot.GetProperty("theme").GetProperty("paletteLight").EnumerateObject()
            .Single(p => string.Equals(p.Name, "primary", StringComparison.OrdinalIgnoreCase)).Value.GetString();

        // no key, and unlisted.test is in no list: anonymous widgets still boot with the theme and the texts of data-culture
        await using var host = await ReadyAsync(fixture.Unlisted("host.html?key=0&culture=de"));

        await Expect(host.Page.Locator("#list-g .cw-sample-list__title")).ToHaveTextAsync("Alle");
        var menu = host.Page.Locator("#list-g .cw-sample-list__menu button");
        await Expect(menu).ToHaveTextAsync("Aktionen");
        var expected = await host.Page.EvaluateAsync<string>("""
            c => { const d = document.createElement('div'); d.style.color = c; document.body.append(d); const v = getComputedStyle(d).color; d.remove(); return v; }
            """, primary);
        expected.ShouldNotBe("rgb(89, 74, 226)"); // MudBlazor's own primary: the color came with the boot call
        (await menu.EvaluateAsync<string>("b => getComputedStyle(b).backgroundColor")).ShouldBe(expected);
        await Expect(host.Page.Locator("#table")).ToContainTextAsync("Melden Sie sich an, um das zu sehen"); // the table needs a key or a sign-in
        host.Errors.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_preview_frame_runs_the_real_widgets_app_under_its_policy()
    {
        fixture.RequireApp();
        await using var host = await fixture.OpenAsync();
        var violations = new List<string>();
        host.Page.Console += (_, m) =>
        {
            if (m.Text.Contains("Content Security Policy", StringComparison.Ordinal)) violations.Add(m.Text);
        };

        var response = await host.Page.GotoAsync(fixture.Api + "widgets/frame?tag=cw-sample-list&attrs=" + Uri.EscapeDataString("""{"page-size":2,"sort":"price"}"""));

        var policy = (await response!.HeaderValueAsync("content-security-policy"))!;
        policy.ShouldContain("'strict-dynamic'");
        policy.ShouldContain("'wasm-unsafe-eval'");
        policy.ShouldContain("'nonce-");
        await Expect(host.Page.Locator("cw-sample-list .cw-sample-list__item")).ToHaveCountAsync(2, new() { Timeout = 60_000 });
        await Expect(host.Page.Locator("cw-sample-list .cw-sample-list__item").First).ToHaveTextAsync("Pea");
        violations.ShouldBeEmpty();
        host.Errors.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_portal_frames_the_preview_and_hears_only_the_frame()
    {
        fixture.RequireApp();
        await using var host = await fixture.OpenAsync(fixture.Portal("portal.html"));
        var frame = host.Page.FrameLocator("iframe");

        await frame.Locator(".cw-sample-picker .mud-select .mud-input-control").ClickAsync(new() { Timeout = 60_000 });
        await frame.Locator(".mud-popover-open .mud-list-item", new() { HasText = "Dairy" }).ClickAsync();

        await host.Page.WaitForFunctionAsync("() => heard.length > 0");
        (await host.Page.EvaluateAsync<string>("() => JSON.stringify(heard)")).ShouldBe("""[{"method":"OnFrameEvent","name":"category-selected","detail":{"category":"Dairy"}}]""");
        // the frame's height reached the page: at least the room popovers need
        (await host.Page.Locator("iframe").EvaluateAsync<string>("f => f.style.height")).ShouldBe("320px");
        host.Errors.ShouldBeEmpty();
    }

    // "As me": the backend serves the frame page on the portal's origin; the widget calls the API through it with the cookie and the CSRF header,
    // never with a token, and no token is in the page
    [Fact]
    public async Task The_portal_preview_runs_as_the_signed_in_user_through_the_backend()
    {
        fixture.RequireApp();
        await using var host = await fixture.OpenAsync();
        await host.Context.AddCookiesAsync([new Cookie { Name = E2EHost.SessionCookie, Value = "1", Url = fixture.Portal("") }]);
        fixture.BackendRequests.Clear();
        var files = RuntimeFiles(host);
        await host.Page.GotoAsync(fixture.Portal("portal-bff.html"));
        var frame = host.Page.FrameLocator("iframe");

        await Expect(frame.Locator("tr.cw-data-table__row").First).ToBeVisibleAsync(new() { Timeout = 60_000 });
        // the runtime's files under a cache key of their own: copies the API's pages cached without Access-Control-Allow-Origin (up to 0.1.54) are
        // not handed to this frame; the files still pass their integrity check
        files.ShouldNotBeEmpty();
        files.ShouldAllBe(url => url.Contains("cw-cors=1"));
        (await frame.Locator("tr.cw-data-table__row").CountAsync()).ShouldBeGreaterThanOrEqualTo(4);
        var reads = fixture.BackendRequests.Where(r => r.Path.StartsWith("/odata/Notes", StringComparison.Ordinal)).ToList();
        reads.ShouldNotBeEmpty();
        reads.ShouldAllBe(r => r.Csrf == "1" && r.Authorization == null && r.Cookie != null && r.Cookie.Contains(E2EHost.SessionCookie));
        var page = host.Page.Frames.Single(f => f.Url.Contains("/bff/widgets/frame", StringComparison.Ordinal));
        (await page.EvaluateAsync<bool>("() => cw.config.bff")).ShouldBeTrue();
        (await page.EvaluateAsync<string?>("() => cw._token()")).ShouldBeNull();
        (await page.ContentAsync()).ShouldNotContain("eyJ"); // no token in the page
    }

    // Chromium sends the Fetch Metadata the backend asks for in the portal's frame, and not when the page is opened on its own (another site's
    // link or popup)
    [Fact]
    public async Task The_backend_frame_opens_only_inside_a_frame_of_the_portal()
    {
        fixture.RequireApp();
        await using var host = await fixture.OpenAsync();
        await host.Context.AddCookiesAsync([new Cookie { Name = E2EHost.SessionCookie, Value = "1", Url = fixture.Portal("") }]);

        var direct = await host.Page.GotoAsync(fixture.Portal("bff/widgets/frame?tag=cw-data-table"));

        direct!.Status.ShouldBe(400);
    }

    // the app's service worker leaves frame navigations to the browser: its own fetch of the frame page would drop Sec-Fetch-Dest iframe, and the
    // backend would answer 400 (Chrome: ERR_INVALID_RESPONSE)
    [Fact]
    public async Task The_backend_frame_opens_on_a_page_the_apps_service_worker_controls()
    {
        fixture.RequireApp();
        await using var host = await fixture.OpenAsync(serviceWorkers: true);
        await host.Context.AddCookiesAsync([new Cookie { Name = E2EHost.SessionCookie, Value = "1", Url = fixture.Portal("") }]);
        await host.Page.GotoAsync(fixture.Portal("portal-bff.html"));
        await host.Page.EvaluateAsync("async () => { await navigator.serviceWorker.register('/service-worker.js'); await navigator.serviceWorker.ready; }");

        var frame = host.Page.WaitForResponseAsync(r => r.Url.Contains("/bff/widgets/frame", StringComparison.Ordinal), new() { Timeout = 60_000 });
        await host.Page.ReloadAsync();

        (await host.Page.EvaluateAsync<bool>("() => navigator.serviceWorker.controller !== null")).ShouldBeTrue();
        (await frame).Status.ShouldBe(200);
        await Expect(host.Page.FrameLocator("iframe").Locator("tr.cw-data-table__row").First).ToBeVisibleAsync(new() { Timeout = 60_000 });
    }

    // without the backend's session the frame shows the widget signed out, and nothing reaches the API with a token
    [Fact]
    public async Task The_backend_frame_without_a_session_is_signed_out()
    {
        fixture.RequireApp();
        await using var host = await fixture.OpenAsync(fixture.Portal("portal-bff.html"));

        await Expect(host.Page.FrameLocator("iframe").Locator(".cw-access-error")).ToBeVisibleAsync(new() { Timeout = 60_000 });
        (await host.Page.FrameLocator("iframe").Locator("tr.cw-data-table__row").CountAsync()).ShouldBe(0);
    }

    // the error the preview showed for a set typed by hand: the API's 404 now names the set
    [Fact]
    public async Task An_unknown_set_is_named()
    {
        fixture.RequireApp();
        await using var host = await fixture.OpenAsync();
        await host.Context.AddCookiesAsync([new Cookie { Name = E2EHost.SessionCookie, Value = "1", Url = fixture.Portal("") }]);
        await host.Page.GotoAsync(fixture.Portal("portal-bff.html?set=Note"));

        await Expect(host.Page.FrameLocator("iframe").Locator(".mud-alert")).ToContainTextAsync("There is no data set Note.", new() { Timeout = 60_000 });
    }

    [Fact]
    public async Task Without_its_frame_src_entry_the_portal_cannot_frame_the_preview()
    {
        fixture.RequireApp();
        await using var host = await fixture.OpenAsync();
        var refused = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        host.Page.Console += (_, m) =>
        {
            if (m.Text.Contains("frame-src", StringComparison.Ordinal)) refused.TrySetResult(m.Text);
        };

        await host.Page.GotoAsync(fixture.Portal("portal.html?bare=1"));

        (await refused.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken)).ShouldContain("violates the following Content Security Policy directive: \"frame-src");
    }

    [Fact]
    public async Task The_captcha_dialog_gives_the_token_and_none_when_the_provider_fails()
    {
        fixture.RequireApp();
        await using var host = await fixture.OpenAsync();
        // the providers' scripts come from their sites, so the tests stand in for them: Turnstile's render and Friendly Captcha's widget events
        await host.Context.RouteAsync("https://captcha.test/turnstile.js", route => route.FulfillAsync(new()
        {
            ContentType = "text/javascript",
            Body = "window.turnstile = { render(el, o) { window.captcha = o; const b = document.createElement('button'); b.id = 'solve'; b.textContent = 'Solve'; b.onclick = () => o.callback('turnstile-token'); el.append(b); } };",
        }));
        await host.Context.RouteAsync("https://captcha.test/friendly.js", route => route.FulfillAsync(new()
        {
            ContentType = "text/javascript",
            Body = "window.frcaptcha = { createWidget(o) { window.captchaElement = o.element; } };",
        }));
        await host.Page.GotoAsync(fixture.Site("host.html"));
        await host.ReadyAsync();
        const string Turnstile = "() => cw._captcha({ type: 'Turnstile', siteKey: 'site', action: 'widget', scriptUrl: 'https://captcha.test/turnstile.js' }, 'Cancel', 'Security check')";
        var dialog = host.Page.GetByRole(AriaRole.Dialog, new() { Name = "Security check" });

        var solved = host.Page.EvaluateAsync<string?>(Turnstile);
        await Expect(dialog).ToBeVisibleAsync();
        (await dialog.EvaluateAsync<bool>("d => d.closest('.cw-root.cw-overlay') !== null")).ShouldBeTrue();
        await host.Page.Locator("#solve").ClickAsync();
        (await solved).ShouldBe("turnstile-token");
        await Expect(dialog).ToHaveCountAsync(0);

        foreach (var callback in (string[])["error-callback", "expired-callback"])
        {
            var failed = host.Page.EvaluateAsync<string?>(Turnstile);
            await Expect(dialog).ToBeVisibleAsync();
            await host.Page.EvaluateAsync("c => captcha[c]('110100')", callback);
            (await failed).ShouldBeNull();
            await Expect(dialog).ToHaveCountAsync(0);
        }

        var cancelled = host.Page.EvaluateAsync<string?>(Turnstile);
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Cancel" }).ClickAsync();
        (await cancelled).ShouldBeNull();

        const string Friendly = "() => cw._captcha({ type: 'FriendlyCaptcha', siteKey: 'site', action: 'widget', scriptUrl: 'https://captcha.test/friendly.js' }, 'Cancel', 'Security check')";
        var friendly = host.Page.EvaluateAsync<string?>(Friendly);
        await Expect(dialog).ToBeVisibleAsync();
        await host.Page.EvaluateAsync("() => captchaElement.dispatchEvent(new CustomEvent('frc:widget.complete', { detail: { response: 'friendly-token' } }))");
        (await friendly).ShouldBe("friendly-token");
        var friendlyFailed = host.Page.EvaluateAsync<string?>(Friendly);
        await Expect(dialog).ToBeVisibleAsync();
        await host.Page.EvaluateAsync("() => captchaElement.dispatchEvent(new CustomEvent('frc:widget.error', { detail: { error: { code: 'network_error' } } }))");
        (await friendlyFailed).ShouldBeNull();
    }
}
