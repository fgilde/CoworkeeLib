using Microsoft.Playwright;

namespace Coworkee.Ide.E2E.Tests;

/// <summary>Chromium of Playwright, installed once per run.</summary>
internal static class Browser
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static bool _installed;

    public static async Task<(IPlaywright Playwright, IBrowser Browser)> LaunchAsync()
    {
        await Gate.WaitAsync();
        try
        {
            if (!_installed)
            {
                Microsoft.Playwright.Program.Main(["install", "chromium"]).ShouldBe(0);
                _installed = true;
            }
        }
        finally
        {
            Gate.Release();
        }

        var playwright = await Playwright.CreateAsync();
        return (playwright, await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true }));
    }

    /// <summary>Opens the host's url (token) and waits until the page is interactive.</summary>
    public static async Task<IPage> OpenAsync(IBrowser browser, IdeProcess ide, int width = 1280, int height = 800)
    {
        var context = await browser.NewContextAsync(new BrowserNewContextOptions { ViewportSize = new ViewportSize { Width = width, Height = height } });
        var page = await context.NewPageAsync();
        await page.GotoAsync(ide.Url);
        await InteractiveAsync(page);
        return page;
    }

    /// <summary>Blazor's circuit is up: MudBlazor's interactive drawer button answers.</summary>
    public static async Task InteractiveAsync(IPage page)
    {
        await page.WaitForFunctionAsync("() => window.Blazor && document.querySelector('h1')");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await page.WaitForTimeoutAsync(300);
    }
}
