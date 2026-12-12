using Coworkee.Cli.Tests;

namespace Coworkee.Ide.E2E.Tests;

/// <summary>
/// The pictures of the website: every page dark and light at 1280x800, with IDE_SCREENSHOTS=&lt;folder&gt;; skipped without it.
/// IDE_SCREENSHOTS_APP=&lt;solution folder&gt; takes a demo app with modules instead of a fresh one.
/// </summary>
public sealed class ScreenshotTests(TemplateFixture template)
{
    // update last: its dry run would leave the log panel on the pages after it
    public static readonly string[] Pages = ["", "modules", "modules/new", "entities", "entities/new?module=Sales", "entities/edit?module=Sales&entity=Order", "migrations", "texts", "options", "permissions", "database", "run", "docs", "update"];

    [Fact]
    public async Task Every_page_dark_and_light()
    {
        var folder = Environment.GetEnvironmentVariable("IDE_SCREENSHOTS");
        Assert.SkipWhen(string.IsNullOrEmpty(folder), "IDE_SCREENSHOTS is not set");
        Directory.CreateDirectory(folder!);
        var app = Environment.GetEnvironmentVariable("IDE_SCREENSHOTS_APP") is { Length: > 0 } demo ? demo : await template.CreateAsync("ide-shots", "--samples", "false");
        var (playwright, browser) = await Browser.LaunchAsync();
        using (playwright)
        await using (browser)
        {
            foreach (var (theme, args) in new[] { ("dark", new[] { "--accent", "#7160e8", "--background", "#1f1f1f", "--foreground", "#e6e6e6", "--font", "Segoe UI", "--font-size", "9" }), ("light", new[] { "--accent", "#0078d4", "--background", "#f5f5f5", "--foreground", "#1e1e1e", "--font", "Segoe UI", "--font-size", "9" }) })
            {
                await using var ide = await IdeProcess.StartAsync(app, theme, "en", null, args);
                var page = await Browser.OpenAsync(browser, ide);
                foreach (var path in Environment.GetEnvironmentVariable("IDE_SCREENSHOTS_PAGES")?.Split(',') ?? Pages)
                {
                    await page.GotoAsync($"{ide.Origin}/{path}");
                    await Browser.InteractiveAsync(page);
                    await page.WaitForTimeoutAsync(1500);

                    // pages that ask the database or run a dry run first: their spinner goes away (ef builds the app, up to two minutes)
                    await page.WaitForFunctionAsync("() => !document.querySelector('.mud-progress-circular, .mud-progress-linear')", null, new() { Timeout = 180_000 });
                    var name = path.Length == 0 ? "overview" : path.Split('?')[0].Replace('/', '-');
                    await page.ScreenshotAsync(new() { Path = Path.Combine(folder!, $"ide-{name}-{theme}.png") });
                }
            }
        }
    }
}
