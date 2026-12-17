using System.Net;
using System.Text.Json;
using Coworkee.Cli.Tests;
using Microsoft.Playwright;

namespace Coworkee.Ide.E2E.Tests;

/// <summary>Every page of <c>coworkee ide</c> on one generated app, one host and one browser for the class.</summary>
public sealed class PagesFixture(TemplateFixture template) : IAsyncLifetime
{
    public IdeProcess Ide { get; private set; } = null!;

    public IPlaywright Playwright { get; private set; } = null!;

    public IBrowser Browser { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        var app = await template.CreateAsync("ide-pages", "--samples", "false");
        Ide = await IdeProcess.StartAsync(app);
        (Playwright, Browser) = await E2E.Tests.Browser.LaunchAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await Browser.DisposeAsync();
        Playwright.Dispose();
        await Ide.DisposeAsync();
    }
}

public sealed class IdePagesTests(PagesFixture fixture) : IClassFixture<PagesFixture>
{
    [Theory]
    [InlineData("/")]
    [InlineData("/update")]
    [InlineData("/modules")]
    [InlineData("/modules/new")]
    [InlineData("/entities")]
    [InlineData("/entities/new")]
    [InlineData("/entities/edit?module=Sales&entity=Order")]
    [InlineData("/migrations")]
    [InlineData("/texts")]
    [InlineData("/options")]
    [InlineData("/permissions")]
    [InlineData("/database")]
    [InlineData("/run")]
    [InlineData("/docs")]
    public async Task Every_page_renders_without_an_error(string path)
    {
        var page = await E2E.Tests.Browser.OpenAsync(fixture.Browser, fixture.Ide);
        var errors = new List<string>();
        page.Console += (_, message) =>
        {
            if (message.Type == "error")
            {
                errors.Add(message.Text);
            }
        };
        page.PageError += (_, error) => errors.Add(error);

        await page.GotoAsync(fixture.Ide.Origin + path);
        await E2E.Tests.Browser.InteractiveAsync(page);
        await page.WaitForTimeoutAsync(1000);

        (await page.Locator("h1").First.IsVisibleAsync()).ShouldBeTrue();
        (await page.Locator("#blazor-error-ui").IsVisibleAsync()).ShouldBeFalse();
        (await page.Locator("[data-testid=page-error]").CountAsync()).ShouldBe(0);
        errors.ShouldBeEmpty();
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task Requests_without_the_token_get_403()
    {
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });

        (await http.GetAsync(fixture.Ide.Origin + "/", TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await http.GetAsync(fixture.Ide.Origin + "/_framework/blazor.web.js", TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var signIn = await http.GetAsync(fixture.Ide.Url, TestContext.Current.CancellationToken);
        signIn.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        signIn.Headers.GetValues("Set-Cookie").ShouldNotBeEmpty();
    }

    [Fact]
    public async Task A_navigate_message_opens_the_page()
    {
        var page = await E2E.Tests.Browser.OpenAsync(fixture.Browser, fixture.Ide);

        await fixture.Ide.SendAsync("""{"navigate":"/texts"}""");

        // Blazor navigates inside the page: no load event
        await page.WaitForFunctionAsync("() => location.pathname === '/texts'");
        await page.Locator("h1", new() { HasText = "Texts" }).WaitForAsync();
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task A_narrow_tool_window_has_the_pages_on_top_and_switches_live_keeping_the_page()
    {
        var page = await E2E.Tests.Browser.OpenAsync(fixture.Browser, fixture.Ide, 300, 700);
        await page.GotoAsync(fixture.Ide.Origin + "/modules/new");
        await E2E.Tests.Browser.InteractiveAsync(page);
        var menu = page.Locator("[data-testid=nav-top] button").First;
        var rail = page.Locator("[data-testid=nav]");

        (await rail.IsVisibleAsync()).ShouldBeFalse();
        (await menu.InnerTextAsync()).Trim().ShouldBe("Modules");
        await page.FillAsync("[data-testid=module-name]", "Orders");

        // wide: the rail again, the menu gone, the page and what was typed kept
        await page.SetViewportSizeAsync(900, 700);
        await rail.WaitForAsync();
        (await rail.BoundingBoxAsync())!.X.ShouldBe(0);
        (await menu.IsVisibleAsync()).ShouldBeFalse();
        (await page.InputValueAsync("[data-testid=module-name]")).ShouldBe("Orders");
        await page.SetViewportSizeAsync(300, 700);
        await menu.WaitForAsync();
        (await page.InputValueAsync("[data-testid=module-name]")).ShouldBe("Orders");

        // keyboard: Enter opens the menu on its first page, the arrow goes to the next
        await menu.FocusAsync();
        await page.Keyboard.PressAsync("Enter");
        await page.Locator(".mud-menu-item").First.WaitForAsync();
        (await page.Locator(".mud-menu-item").AllInnerTextsAsync()).Select(t => t.Trim()).ShouldBe(Components.MainLayout.Pages.Select(p => p.Text));
        await page.WaitForFunctionAsync("() => document.activeElement?.textContent.trim() === 'Overview'");
        await page.Keyboard.PressAsync("ArrowDown");
        await page.WaitForFunctionAsync("() => document.activeElement?.textContent.trim() === 'Assistant'");
        await page.Keyboard.PressAsync("ArrowDown");
        await page.WaitForFunctionAsync("() => document.activeElement?.textContent.trim() === 'Update'");
        await page.Keyboard.PressAsync("Enter");
        await page.WaitForFunctionAsync("() => location.pathname === '/update'");
        await page.WaitForFunctionAsync("() => document.querySelector('[data-testid=nav-top] button').textContent.trim() === 'Update'");

        // no page scrolls sideways at 300px (tables scroll inside their own box)
        foreach (var path in new[] { "/", "/assistant", "/update", "/modules", "/entities", "/migrations", "/texts", "/options", "/permissions", "/database", "/run", "/docs" })
        {
            await page.GotoAsync(fixture.Ide.Origin + path);
            await E2E.Tests.Browser.InteractiveAsync(page);
            (await page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= document.documentElement.clientWidth && document.querySelector('.ide-page').scrollWidth <= document.querySelector('.ide-page').clientWidth"))
                .ShouldBeTrue(path);
        }

        await page.Context.CloseAsync();
    }
}

/// <summary>Writes and messages: each test has its own app and host (one host per solution and IDE).</summary>
public sealed class IdeE2ETests(TemplateFixture template)
{
    private static readonly TimeSpan Long = TimeSpan.FromMinutes(3);

    [Fact]
    public async Task Adding_a_module_and_an_entity_writes_them_and_asks_the_ide_to_open_them()
    {
        var app = await template.CreateAsync("ide-module", "--samples", "false");
        await using var ide = await IdeProcess.StartAsync(app);
        var (playwright, browser) = await Browser.LaunchAsync();
        using (playwright)
        await using (browser)
        {
            var page = await Browser.OpenAsync(browser, ide);
            await page.GotoAsync(ide.Origin + "/modules/new");
            await Browser.InteractiveAsync(page);
            await page.FillAsync("[data-testid=module-name]", "Orders");
            await page.Locator("[data-testid=property-name]").First.FillAsync("Number");
            await page.Locator("[data-testid=property-length]").First.FillAsync("20");
            await page.Locator("[data-testid=command]").Filter(new() { HasText = "Number:" }).WaitForAsync();
            await page.ClickAsync("[data-testid=module-add]");
            await page.Locator("[data-testid=module-added]").WaitForAsync(new() { Timeout = (float)Long.TotalMilliseconds });

            var order = Path.Combine(app, "src", "Shop.Orders", "Domain", "Order.cs");
            File.Exists(order).ShouldBeTrue();
            File.ReadAllText(order).ShouldContain("Number");
            (await ide.WaitForLineAsync(l => Open(l) == order, TimeSpan.FromSeconds(10))).ShouldNotBeNull();
            var reload = await ide.WaitForLineAsync(l => l.Contains("\"reloadSolution\"", StringComparison.Ordinal), TimeSpan.FromSeconds(10));
            reload.ShouldContain("Shop.Orders.csproj");

            await page.GotoAsync(ide.Origin + "/entities/new?module=Orders");
            await Browser.InteractiveAsync(page);
            await page.FillAsync("[data-testid=entity-name]", "Invoice");
            await page.ClickAsync("[data-testid=entity-add]");
            await page.Locator("[data-testid=entity-added]").WaitForAsync(new() { Timeout = (float)Long.TotalMilliseconds });

            var invoice = Path.Combine(app, "src", "Shop.Orders", "Domain", "Invoice.cs");
            File.Exists(invoice).ShouldBeTrue();
            await ide.WaitForLineAsync(l => Open(l) == invoice, TimeSpan.FromSeconds(10));
        }

        OnlyProtocol(ide.StdoutLines);
    }

    [Fact]
    public async Task Editing_a_text_saves_the_language_file()
    {
        var app = await template.CreateAsync("ide-texts", "--samples", "false");
        var file = Directory.GetFiles(Path.Combine(app, "src", "Shop.Contracts", "Localization"), "de.json").Single();
        await using var ide = await IdeProcess.StartAsync(app);
        var (playwright, browser) = await Browser.LaunchAsync();
        using (playwright)
        await using (browser)
        {
            var page = await Browser.OpenAsync(browser, ide);
            await page.GotoAsync(ide.Origin + "/texts");
            await Browser.InteractiveAsync(page);
            var cell = page.Locator("[data-testid=cell-de] textarea").First;
            await cell.FillAsync("Geändert im Test");
            await cell.PressAsync("Tab");

            var until = DateTime.UtcNow.AddSeconds(10);
            while (!File.ReadAllText(file).Contains("Geändert im Test", StringComparison.Ordinal) && DateTime.UtcNow < until)
            {
                await Task.Delay(100, TestContext.Current.CancellationToken);
            }

            File.ReadAllText(file).ShouldContain("Geändert im Test");
        }
    }

    [Fact]
    public async Task A_theme_message_changes_the_colours()
    {
        var app = await template.CreateAsync("ide-theme", "--samples", "false");
        await using var ide = await IdeProcess.StartAsync(app, "dark");
        var (playwright, browser) = await Browser.LaunchAsync();
        using (playwright)
        await using (browser)
        {
            var page = await Browser.OpenAsync(browser, ide);
            (await Background(page)).ShouldNotBe("rgb(255, 255, 255)");

            await ide.SendAsync("""{"theme":"light","background":"#ffffff","foreground":"#000000","accent":"#0078d4"}""");

            await page.WaitForFunctionAsync("() => getComputedStyle(document.body).backgroundColor === 'rgb(255, 255, 255)'");
            (await Background(page)).ShouldBe("rgb(255, 255, 255)");
        }

        OnlyProtocol(ide.StdoutLines);
    }

    [Fact]
    public async Task Nothing_but_protocol_lines_reach_stdout()
    {
        var app = await template.CreateAsync("ide-stdout", "--samples", "false");
        await using var ide = await IdeProcess.StartAsync(app);
        var (playwright, browser) = await Browser.LaunchAsync();
        using (playwright)
        await using (browser)
        {
            var page = await Browser.OpenAsync(browser, ide);
            await page.GotoAsync(ide.Origin + "/run");
            await Browser.InteractiveAsync(page);

            // the doctor writes a lot; it belongs into the log panel, not on stdout
            await page.ClickAsync("[data-testid=run-doctor]");
            await page.Locator("[data-testid=log-panel] .ide-log-line").First.WaitForAsync(new() { Timeout = (float)Long.TotalMilliseconds });
            await page.Locator("[data-testid=log-cancel]").WaitForAsync(new() { State = WaitForSelectorState.Detached, Timeout = (float)Long.TotalMilliseconds });
            await ide.SendAsync("not json");
            await ide.SendAsync("""{"navigate":"https://example.com"}""");
        }

        ide.StdoutLines.ShouldNotBeEmpty();
        OnlyProtocol(ide.StdoutLines);
    }

    private static Task<string> Background(IPage page) => page.EvaluateAsync<string>("() => getComputedStyle(document.body).backgroundColor");

    private static string? Open(string line)
    {
        using var json = JsonDocument.Parse(line);
        return json.RootElement.TryGetProperty("open", out var open) ? Path.GetFullPath(open.GetString()!) : null;
    }

    private static void OnlyProtocol(IReadOnlyList<string> lines)
    {
        foreach (var line in lines)
        {
            using var json = JsonDocument.Parse(line);
            json.RootElement.ValueKind.ShouldBe(JsonValueKind.Object, line);
            json.RootElement.EnumerateObject().Select(p => p.Name).Intersect(["url", "open", "notify", "reloadSolution", "version"]).ShouldNotBeEmpty(line);
        }
    }
}
