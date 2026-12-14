using System.Net;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Theming;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.AuthServer.Tests;

/// <summary>A registered template (AuthApp: TestFrame with Pages/_DesignTestFrame.cshtml in this assembly, Ghost without view) renders every account page.</summary>
public sealed class SignInTemplateTests(AuthApp app) : IAsyncLifetime
{
    private AuthServerOptions Options => app.App.Services.GetRequiredService<IOptionsMonitor<AuthServerOptions>>().CurrentValue;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await app.SetupAsync();
        await app.SetSettingAsync("Account.AllowRegistration", "true");
        await app.App.Services.GetRequiredService<HybridCache>().RemoveByTagAsync("coworkee:settings", Ct);
        await app.App.Services.GetRequiredService<HybridCache>().RemoveAsync("coworkee:auth-branding", Ct);
    }

    public ValueTask DisposeAsync()
    {
        Options.Design = new SignInDesign();
        return ValueTask.CompletedTask;
    }

    [Theory]
    [InlineData("/Account/Login")]
    [InlineData("/Account/Register")]
    [InlineData("/Account/ForgotPassword")]
    [InlineData("/Account/ResetPassword?code=x")]
    public async Task Every_account_page_renders_through_the_template(string path)
    {
        Options.Design = new SignInDesign { Layout = "TestFrame" };

        var html = await GetAsync(path);

        html.ShouldContain("<div class=\"frame panel\" data-testid=\"test-frame\">");
        html.ShouldContain("class=\"layout-testframe");
        html.ShouldContain("data-testid=\"brand\"");
    }

    // the pages above stand for every account page: none sets a layout of its own, so each one takes the design's through _ViewStart
    [Fact]
    public void No_account_page_picks_its_own_layout()
    {
        var pages = Path.Combine(Source(), "..", "..", "src", "Coworkee.AuthServer", "Pages", "Account");
        var own = Directory.EnumerateFiles(pages, "*.cshtml", SearchOption.AllDirectories)
            .Where(f => !Path.GetFileName(f).StartsWith('_') && System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(f), @"\bLayout\s*="))
            .Select(Path.GetFileName);

        // the captcha test is a bare page in a frame of the admin page
        own.ShouldBe(["CaptchaTest.cshtml"]);
    }

    [Fact]
    public async Task The_template_gets_the_shared_partials()
    {
        Options.Design = new SignInDesign { Layout = "TestFrame", CardLogoUrl = "/word.svg", LanguageSwitch = SignInLanguageSwitch.List };

        var html = await GetAsync("/Account/Login");

        var frame = html[html.IndexOf("data-testid=\"test-frame\"", StringComparison.Ordinal)..];
        frame.ShouldContain("data-testid=\"card-logo\"");
        frame.ShouldContain("data-testid=\"language-switch\"");
    }

    [Fact]
    public async Task A_template_without_its_view_falls_back_to_the_default_layout_and_warns()
    {
        Options.Design = new SignInDesign { Layout = "Ghost" };

        var html = await GetAsync("/Account/Login");

        html.ShouldContain("data-design=\"slide\"");
        html.ShouldNotContain("test-frame");
        app.Warnings.Messages.ShouldContain("Sign-in template Ghost has no view Pages/_DesignGhost.cshtml; the pages show the default layout.");
        app.Warnings.Messages.ShouldNotContain(m => m.Contains("Sign-in template TestFrame", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Template_assets_are_served_by_the_auth_server()
    {
        using var response = await app.Browser().GetAsync("/test-frame.css", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(Ct)).ShouldContain(".frame");
    }

    private static string Source([System.Runtime.CompilerServices.CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;

    private async Task<string> GetAsync(string path)
    {
        using var response = await app.Browser().GetAsync(path, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await response.Content.ReadAsStringAsync(Ct);
    }
}
