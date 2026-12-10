using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Coworkee.Widgets.E2E.Tests;

/// <summary>
/// The popup sign-in of Task 9 in a real browser: the login page signs in at the auth server (routes of the test: <c>/connect/authorize</c> answers
/// with a code, <c>/connect/token</c> with a token the API accepts) and posts the token to the opener, only at an allowed site.
/// </summary>
public sealed class LoginPopupTests(E2EHost fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_token_reaches_only_an_allowed_opener()
    {
        fixture.RequireApp();
        var (user, name) = await fixture.UserAsync();

        await using var allowed = await fixture.OpenAsync();
        var auth = await AuthServer.RouteAsync(allowed.Context, fixture, fixture.Token(user, name));
        await allowed.Page.GotoAsync(fixture.Site("host.html"));
        await allowed.ReadyAsync();
        var popupOpens = allowed.Page.WaitForPopupAsync();
        var login = allowed.Page.EvaluateAsync<string>("() => cw.login().then(r => r.name)");
        var popup = await popupOpens;

        // the user's first time on this site: the consent, whose buttons wait 500 ms with the focus before they take a click or a key
        await popup.Locator("#actions:not([hidden])").WaitForAsync();
        var allow = popup.Locator("#allow");
        (await allow.IsDisabledAsync()).ShouldBeTrue();
        (await popup.EvaluateAsync<string?>("() => document.activeElement?.id")).ShouldNotBe("allow");
        await Expect(popup.Locator("#message")).ToContainTextAsync(fixture.SiteOrigin);
        await Expect(allow).ToBeEnabledAsync();
        await allow.ClickAsync();

        (await login).ShouldBe(name);
        await Expect(allowed.Page.Locator("#sign-in")).ToContainTextAsync("Signed in as " + name);
        var messages = await allowed.Page.EvaluateAsync<JsonElement>("() => messages.filter(m => m?.type === 'cw-login')");
        messages.GetArrayLength().ShouldBe(1);
        auth.Prompts.ShouldBe(["none"]);

        // a site in no list: the login page refuses before it signs in, nothing is posted, the promise rejects when the window closes
        await using var unlisted = await fixture.OpenAsync();
        var noAuth = await AuthServer.RouteAsync(unlisted.Context, fixture, fixture.Token(user, name));
        await unlisted.Page.GotoAsync(fixture.Unlisted("host.html?key=0"));
        await unlisted.ReadyAsync();
        popupOpens = unlisted.Page.WaitForPopupAsync();
        var refused = unlisted.Page.EvaluateAsync<string>("() => cw.login().then(() => 'signed in', e => e.message)");
        popup = await popupOpens;

        await Expect(popup.Locator("#message")).ToContainTextAsync("This site may not sign in");
        await popup.CloseAsync();

        (await refused).ShouldContain("closed");
        noAuth.Prompts.ShouldBeEmpty();
        (await unlisted.Page.EvaluateAsync<JsonElement>("() => messages")).GetArrayLength().ShouldBe(0);
        await Expect(unlisted.Page.Locator("#sign-in .cw-sign-in__button")).ToContainTextAsync("Sign in");
    }

    [Fact]
    public async Task A_first_login_opens_one_popup()
    {
        fixture.RequireApp();
        var (user, name) = await fixture.UserAsync();
        var token = fixture.Token(user, name);
        await using var host = await fixture.OpenAsync();
        // not signed in at the auth server yet: prompt=none answers consent_required, and the login page goes on interactively in the same window
        var auth = await AuthServer.RouteAsync(host.Context, fixture, token, interactionRequired: true);
        await host.Page.GotoAsync(fixture.Site("host.html"));
        await host.ReadyAsync();
        var pages = new List<IPage>();
        host.Context.Page += (_, page) => pages.Add(page);
        // the table follows the sign-in and reads the notes as the user: the errors are checked once that read has answered
        var signedInRead = host.Page.WaitForResponseAsync(r => r.Url.Contains("/odata/Notes", StringComparison.Ordinal)
            && r.Request.Headers.TryGetValue("authorization", out var authorization) && authorization == "Bearer " + token);

        // a real click on the widget: through Blazor to window.open, which needs the click's user activation
        var popupOpens = host.Page.WaitForPopupAsync();
        await host.Page.Locator("#sign-in .cw-sign-in__button").ClickAsync();
        var popup = await popupOpens;
        await Expect(popup.Locator("#allow")).ToBeEnabledAsync();
        await popup.Locator("#allow").ClickAsync();

        await Expect(host.Page.Locator("#sign-in")).ToContainTextAsync("Signed in as " + name);
        (await signedInRead).Status.ShouldBe(200);
        await Expect(host.Page.Locator("#table tr.cw-data-table__row")).ToHaveCountAsync(4);
        pages.ShouldBe([popup]);
        auth.Prompts.ShouldBe(["none", null]);
        auth.Pages.ShouldAllBe(p => p == popup);
        host.Errors.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_token_posted_just_before_the_window_closes_still_signs_in()
    {
        fixture.RequireApp();
        await using var host = await fixture.OpenAsync();
        // the auth server answers 204: the browser stays on the login page, which the test drives
        await host.Context.RouteAsync(E2EHost.Authority + "/**", route => route.FulfillAsync(new() { Status = 204 }));
        await host.Page.GotoAsync(fixture.Site("host.html"));
        await host.ReadyAsync();
        var popupOpens = host.Page.WaitForPopupAsync();
        // the page holds the login page's message until cw.js's poll has seen the window closed, then delivers it 250 ms later: the queued
        // message of a window that closed itself (the poll looks every 500 ms from cw.login(), so its tick is known)
        var login = host.Page.EvaluateAsync<string>("""
            async () => {
              let held = null, popup = null;
              addEventListener('message', e => { if (e.data?.type === 'cw-login' && !e.replay) { e.stopImmediatePropagation(); held = e; } }, true);
              const open = window.open;
              window.open = (...args) => (popup = open.apply(window, args));
              const started = performance.now();
              const result = cw.login().then(r => r.name, e => 'rejected: ' + e.message);
              await new Promise(r => { const i = setInterval(() => { if (popup?.closed && held) { clearInterval(i); r(); } }, 5); });
              const tick = started + Math.ceil((performance.now() - started) / 500) * 500;
              await new Promise(r => setTimeout(r, tick + 250 - performance.now()));
              const replay = new MessageEvent('message', { data: held.data, origin: held.origin, source: held.source });
              replay.replay = true;
              dispatchEvent(replay);
              return result;
            }
            """);
        var popup = await popupOpens;
        await popup.WaitForLoadStateAsync();

        await popup.EvaluateAsync("""
            ([token, origin]) => { opener.postMessage({ type: 'cw-login', access_token: token, name: 'Racer', expires_in: 3600 }, origin); window.close(); }
            """, new[] { fixture.Token(fixture.AdminId, E2EHost.AdminName), fixture.SiteOrigin });

        (await login).ShouldBe("Racer");
    }

    [Fact]
    public async Task The_login_page_keeps_its_opener_and_sends_one_policy()
    {
        fixture.RequireApp();
        using var api = new HttpClient { BaseAddress = new Uri(fixture.Api) };

        using var response = await api.GetAsync("widgets/login?culture=en", Ct);

        response.EnsureSuccessStatusCode();
        response.Headers.GetValues("Content-Security-Policy").ShouldHaveSingleItem().ShouldContain("frame-ancestors 'none'");
        // a Cross-Origin-Opener-Policy other than unsafe-none would cut the popup from the page that opened it
        (response.Headers.TryGetValues("Cross-Origin-Opener-Policy", out var coop) ? coop.Single() : "unsafe-none").ShouldBe("unsafe-none");
    }

    [Fact]
    public async Task A_signed_in_table_reloads_when_a_row_changes()
    {
        fixture.RequireApp();
        await using var host = await fixture.OpenAsync();
        await AuthServer.RouteAsync(host.Context, fixture, fixture.Token(fixture.AdminId, E2EHost.AdminName));
        var sockets = new List<string>();
        var (negotiations, signalr, reads) = (0, 0, 0);
        var output = TestContext.Current.TestOutputHelper!;
        host.Page.WebSocket += (_, socket) => sockets.Add(socket.Url);
        host.Page.Request += (_, request) =>
        {
            if (request.Url.Contains("/negotiate", StringComparison.Ordinal)) negotiations++;
            if (request.Url.Contains("/_framework/Microsoft.AspNetCore.SignalR.Client.Core", StringComparison.Ordinal))
            {
                signalr++;
                output.WriteLine("SignalR downloaded: " + request.Url);
            }

            if (request.Url.Contains("/odata/Notes", StringComparison.Ordinal)) Interlocked.Increment(ref reads);
        };
        await host.Page.GotoAsync(fixture.Site("host.html"));
        await host.ReadyAsync();
        var rows = host.Page.Locator("#table tr.cw-data-table__row");
        await Expect(rows).ToHaveCountAsync(4); // with the key: no realtime
        signalr.ShouldBe(0); // not downloaded before someone signs in
        var keyed = reads;

        var popupOpens = host.Page.WaitForPopupAsync();
        var login = host.Page.EvaluateAsync<string>("() => cw.login().then(r => r.name)");
        var popup = await popupOpens;
        var allow = popup.Locator("#allow");
        var consent = allow.WaitForAsync(new() { State = WaitForSelectorState.Visible });
        _ = consent.ContinueWith(t => t.Exception, TaskScheduler.Default); // observed: it times out when no consent is asked
        if (await Task.WhenAny(login, consent) != login)
        {
            await Expect(allow).ToBeEnabledAsync();
            await allow.ClickAsync(); // the administrator's first sign-in on this site
        }

        (await login).ShouldBe(E2EHost.AdminName);
        // the table follows the set as the signed-in user, then reads once: after that read the subscription is there
        await WaitForAsync(() => reads > keyed);
        int signedIn;
        do
        {
            signedIn = reads;
            await Task.Delay(1000, Ct); // no further read follows the sign-in
        }
        while (reads != signedIn);

        var id = await fixture.AddNoteAsync("Echo");
        try
        {
            await Expect(rows).ToHaveCountAsync(5);
            await Expect(rows.Last).ToHaveTextAsync("Echo");
            reads.ShouldBeGreaterThan(signedIn); // the reload came from the hub's message
        }
        finally
        {
            await fixture.RemoveNoteAsync(id);
        }

        // the hub without negotiate (a cross-origin POST no widget site is granted), the token in the WebSocket's query
        var socketUrl = sockets.ShouldHaveSingleItem();
        socketUrl.ShouldStartWith(fixture.Api.Replace("http://", "ws://", StringComparison.Ordinal) + "hubs/realtime");
        socketUrl.ShouldContain("access_token=");
        negotiations.ShouldBe(0);
        signalr.ShouldBe(1);
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (var i = 0; i < 300 && !condition(); i++) await Task.Delay(100, Ct);
        condition().ShouldBeTrue();
    }

    /// <summary>The auth server of the tests: answers the authorize redirect with a code (or, once, with <c>consent_required</c>) and the code with a token.</summary>
    private sealed class AuthServer
    {
        public List<string?> Prompts { get; } = [];

        public List<IPage> Pages { get; } = [];

        public static async Task<AuthServer> RouteAsync(IBrowserContext context, E2EHost fixture, string token, bool interactionRequired = false)
        {
            var server = new AuthServer();
            await context.RouteAsync(E2EHost.Authority + "/connect/authorize**", async route =>
            {
                var query = QueryHelpers.ParseQuery(new Uri(route.Request.Url).Query);
                var prompt = query.TryGetValue("prompt", out var value) ? value.ToString() : null;
                lock (server)
                {
                    server.Prompts.Add(prompt);
                    server.Pages.Add(route.Request.Frame.Page);
                }

                var answer = prompt == "none" && interactionRequired ? "error=consent_required" : "code=the-code";
                await route.FulfillAsync(new()
                {
                    Status = 302,
                    Headers = new Dictionary<string, string> { ["Location"] = $"{query["redirect_uri"]}?{answer}&state={Uri.EscapeDataString(query["state"].ToString())}" },
                });
            });
            await context.RouteAsync(E2EHost.Authority + "/connect/token", route => route.FulfillAsync(new()
            {
                Status = 200,
                ContentType = "application/json",
                Headers = new Dictionary<string, string> { ["Access-Control-Allow-Origin"] = fixture.Api.TrimEnd('/') },
                Body = JsonSerializer.Serialize(new { access_token = token, id_token = token, token_type = "Bearer", expires_in = 3600 }),
            }));
            return server;
        }
    }
}
