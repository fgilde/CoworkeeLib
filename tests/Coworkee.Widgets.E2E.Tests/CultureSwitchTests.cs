using static Microsoft.Playwright.Assertions;

namespace Coworkee.Widgets.E2E.Tests;

/// <summary>The page-wide language: <c>cw-language-switch</c> and <c>cw.setCulture</c> switch every widget without a reload and keep the choice.</summary>
public sealed class CultureSwitchTests(E2EHost fixture)
{
    // CW_SCREENSHOTS names a folder: the picture of the docs (website/docs/assets/screenshots) is left there
    private static readonly string? Screenshots = Environment.GetEnvironmentVariable("CW_SCREENSHOTS");

    [Fact]
    public async Task The_language_switch_turns_every_widget_live_and_the_choice_outlasts_a_reload()
    {
        fixture.RequireApp();
        await using var host = await fixture.OpenAsync(fixture.Site("host.html?culture=en"));
        await host.ReadyAsync();
        var page = host.Page;
        var title = page.Locator("#list-g .cw-sample-list__title");
        await Expect(title).ToHaveTextAsync("All");
        await page.EvaluateAsync("""
            () => {
              window.cultures = [];
              document.addEventListener('cw-culture-changed', e => cultures.push('page:' + e.detail.culture));
              document.addEventListener('culture-changed', e => cultures.push('widget:' + e.detail.culture));
              const s = document.createElement('cw-language-switch');
              s.id = 'lang';
              s.setAttribute('languages', 'de,en');
              document.getElementById('widgets').append(s);
            }
            """);

        await page.Locator("#lang button").ClickAsync();
        var items = page.Locator(".mud-popover-open [data-culture]");
        await Expect(items).ToHaveCountAsync(2);
        (await items.EvaluateAllAsync<string[]>("e => e.map(i => i.dataset.culture)")).ShouldBe(["de", "en"]);
        if (Screenshots is { Length: > 0 } && await page.Locator("#lang button").BoundingBoxAsync() is { } box
            && await page.Locator(".mud-popover-open").BoundingBoxAsync() is { } menu)
        {
            // the button and its open menu, wherever the menu opens
            float left = Math.Min(box.X, menu.X) - 24, top = Math.Min(box.Y, menu.Y) - 24;
            await page.ScreenshotAsync(new()
            {
                Path = Path.Combine(Screenshots, "web-components-language-switch-light.png"), Animations = Microsoft.Playwright.ScreenshotAnimations.Disabled,
                Clip = new()
                {
                    X = Math.Max(0, left), Y = Math.Max(0, top),
                    Width = Math.Max(box.X + box.Width, menu.X + menu.Width) + 24 - Math.Max(0, left),
                    Height = Math.Max(box.Y + box.Height, menu.Y + menu.Height) + 24 - Math.Max(0, top),
                },
            });
        }

        await page.Locator(".mud-popover-open [data-culture=de]").ClickAsync();

        // live: no reload, every widget in German, the switch names its language
        await Expect(title).ToHaveTextAsync("Alle");
        await Expect(page.Locator("#list-g .cw-sample-list__menu button")).ToHaveTextAsync("Aktionen");
        await Expect(page.Locator("#lang button")).ToContainTextAsync("Deutsch");
        (await page.EvaluateAsync<string[]>("() => cultures")).ShouldBe(["widget:de", "page:de"]);
        (await page.EvaluateAsync<string>("() => localStorage.getItem('cw.culture')")).ShouldBe("de");
        (await page.EvaluateAsync<string>("() => cw.config.culture")).ShouldBe("de");

        // the choice wins over data-culture on the next load
        await page.ReloadAsync();
        await host.ReadyAsync();
        await Expect(title).ToHaveTextAsync("Alle");

        // the page switches back on its own
        await page.EvaluateAsync("() => cw.setCulture('en')");
        await Expect(title).ToHaveTextAsync("All");
        (await page.EvaluateAsync<string>("() => localStorage.getItem('cw.culture')")).ShouldBe("en");
        host.Errors.ShouldBeEmpty();
    }

    [Fact]
    public async Task Only_languages_the_app_offers_are_kept_and_a_switch_before_the_widgets_run_reaches_them()
    {
        fixture.RequireApp();
        await using var host = await fixture.OpenAsync(fixture.Site("host.html?culture=en"));
        var page = host.Page;
        var title = page.Locator("#list-g .cw-sample-list__title");

        // a stored language the app does not offer (switched off since) is dropped: data-culture applies
        await page.EvaluateAsync("() => localStorage.setItem('cw.culture', 'tlh')");
        await page.ReloadAsync();
        await host.ReadyAsync();
        await Expect(title).ToHaveTextAsync("All");
        (await page.EvaluateAsync<string?>("() => localStorage.getItem('cw.culture')")).ShouldBeNull();
        (await page.EvaluateAsync<string>("() => cw.config.culture")).ShouldBe("en");

        // refused, not kept; another form of an offered language finds it
        (await page.EvaluateAsync<string>("() => cw.setCulture('tlh').then(() => 'switched', e => e.message)")).ShouldContain("not switched on");
        (await page.EvaluateAsync<string?>("() => localStorage.getItem('cw.culture')")).ShouldBeNull();
        await page.EvaluateAsync("() => cw.setCulture('de-AT')");
        await Expect(title).ToHaveTextAsync("Alle");
        (await page.EvaluateAsync<string>("() => localStorage.getItem('cw.culture')")).ShouldBe("de");

        // a page that switches as soon as the loader runs, before the widgets started: they start in that language and the choice is kept
        await using var early = await fixture.OpenAsync();
        await early.Context.AddInitScriptAsync("const t = setInterval(() => { if (window.cw?.setCulture) { clearInterval(t); cw.setCulture('de'); } }, 1);");
        await early.Page.GotoAsync(fixture.Site("host.html?culture=en"));
        await early.ReadyAsync();
        await Expect(early.Page.Locator("#list-g .cw-sample-list__title")).ToHaveTextAsync("Alle");
        (await early.Page.EvaluateAsync<string>("() => localStorage.getItem('cw.culture')")).ShouldBe("de");
        host.Errors.ShouldBeEmpty();
        early.Errors.ShouldBeEmpty();
    }

    // Swahili is a language the browser knows but the app does not offer: the early switch is undone once the app's languages are known
    [Fact]
    public async Task An_early_switch_to_a_language_the_app_does_not_offer_gives_way_to_the_pages()
    {
        fixture.RequireApp();
        await using var host = await fixture.OpenAsync();
        await host.Context.AddInitScriptAsync("""
            window.cultures = [];
            document.addEventListener('cw-culture-changed', e => cultures.push(e.detail.culture));
            const t = setInterval(() => { if (window.cw?.setCulture) { clearInterval(t); cw.setCulture('sw'); } }, 1);
            """);
        await host.Page.GotoAsync(fixture.Site("host.html?culture=en"));
        await host.ReadyAsync();

        await Expect(host.Page.Locator("#list-g .cw-sample-list__title")).ToHaveTextAsync("All");
        await host.Page.WaitForFunctionAsync("() => cultures.length === 2");
        (await host.Page.EvaluateAsync<string[]>("() => cultures")).ShouldBe(["sw", "en"]);
        (await host.Page.EvaluateAsync<string>("() => cw.config.culture")).ShouldBe("en");
        (await host.Page.EvaluateAsync<string?>("() => localStorage.getItem('cw.culture')")).ShouldBeNull();
        host.Errors.ShouldBeEmpty();
    }
}
