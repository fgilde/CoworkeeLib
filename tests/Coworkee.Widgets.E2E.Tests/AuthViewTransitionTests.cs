using Coworkee.Contracts.Theming;
using Microsoft.Playwright;

namespace Coworkee.Widgets.E2E.Tests;

/// <summary>
/// The cross-document view transition of the account pages (<c>@view-transition</c>): Chromium skips an incoming transition whose page does not opt
/// in by its first frame and reports that as an unhandled "InvalidStateError: Transition was aborted because of invalid state. ViewTransition opt-in
/// disabled". Neither a slow style sheet nor a page of the auth server without the account layout (OpenIddict's form_post answer) may raise it.
/// </summary>
public sealed class AuthViewTransitionTests(E2EHost fixture)
{
    [Fact]
    public async Task An_account_page_whose_style_sheet_comes_late_takes_the_transition_without_an_error()
    {
        var auth = await fixture.AuthAsync();
        auth.UseLayout(SignInLayouts.Card);
        await using var host = await fixture.OpenAsync();
        var page = host.Page;
        await page.GotoAsync(auth.Url + "/Account/Login?ui-culture=en");
        await page.WaitForLoadStateAsync(LoadState.Load);

        // the next page's auth.css after its body: the rule in it is not there when the page is parsed
        await host.Context.RouteAsync("**/auth-assets/auth.css*", async route =>
        {
            await Task.Delay(400);
            await route.ContinueAsync();
        });
        // the transition still runs: pagereveal of the new page carries it
        await page.AddInitScriptAsync("addEventListener('pagereveal', e => window.transitioned = !!e.viewTransition)");
        await page.EvaluateAsync("url => location.href = url", auth.Url + "/Account/ForgotPassword?ui-culture=en");
        await RevealedAsync(page, "/Account/ForgotPassword");

        host.Errors.ShouldBeEmpty();
        (await page.EvaluateAsync<bool>("() => window.transitioned === true")).ShouldBeTrue();
    }

    [Fact]
    public async Task A_page_of_the_auth_server_without_the_account_layout_is_reached_without_an_error()
    {
        var auth = await fixture.AuthAsync();
        auth.UseLayout(SignInLayouts.Card);
        await using var host = await fixture.OpenAsync();
        var page = host.Page;
        // like OpenIddict's form_post answer: same origin, own HTML without the opt-in
        await host.Context.RouteAsync(auth.Url + "/connect/plain", route => route.FulfillAsync(new()
        {
            ContentType = "text/html; charset=utf-8",
            Body = "<!doctype html><html><head><title>plain</title></head><body><p>plain</p></body></html>",
        }));
        await page.GotoAsync(auth.Url + "/Account/Login?ui-culture=en");
        await page.WaitForLoadStateAsync(LoadState.Load);

        await page.EvaluateAsync("url => location.href = url", auth.Url + "/connect/plain");
        await RevealedAsync(page, "/connect/plain");

        host.Errors.ShouldBeEmpty();
    }

    // the new page showed its first frames (pagereveal and the transition's start lie before them) and the rejection had its turn
    private static async Task RevealedAsync(IPage page, string path)
    {
        await page.WaitForURLAsync(url => url.Contains(path, StringComparison.Ordinal), new() { WaitUntil = WaitUntilState.Load });
        await page.EvaluateAsync("() => new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r)))");
        await page.WaitForTimeoutAsync(1_000);
    }
}
