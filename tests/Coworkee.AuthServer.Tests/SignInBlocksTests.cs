using System.Net;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Theming;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.AuthServer.Tests;

/// <summary>The blocks of a sign-in design on the account pages: each shows only when set, and nothing a stored or previewed value holds escapes its check.</summary>
public sealed partial class SignInBlocksTests(AuthApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;

    private AuthServerOptions Options => app.App.Services.GetRequiredService<IOptionsMonitor<AuthServerOptions>>().CurrentValue;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _setup = await app.SetupAsync();
        // as the pins were taken
        await app.SetSettingAsync("Account.AllowRegistration", "true");
        await app.App.Services.GetRequiredService<HybridCache>().RemoveByTagAsync("coworkee:settings", Ct);
        await ForgetBrandingAsync();
    }

    public async ValueTask DisposeAsync()
    {
        Options.Design = new SignInDesign();
        await ForgetBrandingAsync();
    }

    [Fact]
    public async Task A_bundled_font_is_served_and_named_on_the_body()
    {
        Options.Design = new SignInDesign { Layout = SignInLayouts.Card, Font = "montserrat" };

        var html = await GetAsync("/Account/Login");

        html.ShouldContain("@font-face{font-family:\"Montserrat\"");
        html.ShouldContain("--font:\"Montserrat\",system-ui,sans-serif");
        var file = html[(html.IndexOf("url(\"", StringComparison.Ordinal) + 5)..];
        file = file[..file.IndexOf('"', StringComparison.Ordinal)];
        file.ShouldStartWith(AuthAssets.BasePath + "/fonts/montserrat-");
        using var font = await app.Browser().GetAsync(file, Ct);
        font.StatusCode.ShouldBe(HttpStatusCode.OK);
        font.Content.Headers.ContentType!.MediaType.ShouldBe("font/woff2");
        font.Headers.CacheControl!.ToString().ShouldContain("immutable");
    }

    [Fact]
    public async Task An_uploaded_font_wins_and_its_origin_joins_the_policy()
    {
        Options.Design = new SignInDesign { Layout = SignInLayouts.Card, Font = "Montserrat", FontUrl = "https://files.test/brand.woff2" };

        using var response = await app.Browser().GetAsync("/Account/Login", Ct);
        var html = await response.Content.ReadAsStringAsync(Ct);

        html.ShouldContain("font-family:\"SignInFont\"");
        html.ShouldContain("url(\"https://files.test/brand.woff2\") format(\"woff2\")");
        html.ShouldContain("--font:\"SignInFont\",system-ui,sans-serif");
        html.ShouldNotContain("font-family:\"Montserrat\"");
        response.Headers.GetValues("Content-Security-Policy").Single().ShouldContain("font-src 'self' https://files.test;");
    }

    [Theory]
    [InlineData(SignInCorners.Soft, "--radius:4px")]
    [InlineData(SignInCorners.Square, "--radius:0")]
    public async Task Corners_set_the_radius(SignInCorners corners, string radius)
    {
        Options.Design = new SignInDesign { Layout = SignInLayouts.Card, Corners = corners };

        Body(await GetAsync("/Account/Login")).ShouldContain($"style=\"{radius}\"");
    }

    [Fact]
    public async Task Round_corners_keep_the_themes_radius()
    {
        Options.Design = new SignInDesign { Layout = SignInLayouts.Card, Corners = SignInCorners.Round };

        Body(await GetAsync("/Account/Login")).ShouldNotContain("--radius");
    }

    [Fact]
    public async Task The_accent_replaces_the_primary_color_with_readable_text()
    {
        Options.Design = new SignInDesign { Layout = SignInLayouts.Card, Accent = "#002C61" };

        Body(await GetAsync("/Account/Login")).ShouldContain("--signal:#002c61;--on-signal:#ffffff");
    }

    [Theory]
    [InlineData(SignInFieldStyle.Inline, "fields-inline")]
    [InlineData(SignInFieldStyle.Floating, "fields-floating")]
    public async Task Field_styles_set_their_class(SignInFieldStyle style, string css)
    {
        Options.Design = new SignInDesign { Layout = SignInLayouts.Card, FieldStyle = style };

        (await GetAsync("/Account/Login")).ShouldContain($"class=\"layout-card {css}\"");
    }

    [Fact]
    public async Task Stacked_fields_are_todays_look()
    {
        Options.Design = new SignInDesign { Layout = SignInLayouts.Card, FieldStyle = SignInFieldStyle.Stacked };

        Pins.ShouldMatch(Pins.Normalize(await GetAsync("/Account/Login")), "card-login.html");
    }

    public static TheoryData<string> Hostile => ["accent", "font", "font-url-script", "font-url-exe", "field-style", "corners"];

    [Theory]
    [MemberData(nameof(Hostile))]
    public async Task Hostile_block_values_never_reach_the_page(string value)
    {
        Options.Design = value switch
        {
            "accent" => new SignInDesign { Layout = SignInLayouts.Card, Accent = "red;}body{x" },
            "font" => new SignInDesign { Layout = SignInLayouts.Card, Font = "../x" },
            "font-url-script" => new SignInDesign { Layout = SignInLayouts.Card, FontUrl = "javascript:x" },
            "font-url-exe" => new SignInDesign { Layout = SignInLayouts.Card, FontUrl = "https://x.test/a.exe" },
            "field-style" => new SignInDesign { Layout = SignInLayouts.Card, FieldStyle = (SignInFieldStyle)99 },
            _ => new SignInDesign { Layout = SignInLayouts.Card, Corners = (SignInCorners)99 },
        };

        using var response = await app.Browser().GetAsync("/Account/Login", Ct);
        var html = await response.Content.ReadAsStringAsync(Ct);

        Pins.ShouldMatch(Pins.Normalize(html), "card-login.html");
        html.ShouldNotContain("@font-face");
        response.Headers.GetValues("Content-Security-Policy").Single().ShouldNotContain("font-src");
    }

    [Theory]
    [InlineData("/auth-assets/fonts/x.woff2")]
    [InlineData("/auth-assets/fonts/..%2Fauth.css")]
    [InlineData("/auth-assets/fonts/auth.css")]
    public async Task Font_files_other_than_the_bundled_ones_are_not_served(string path)
    {
        using var response = await app.Browser().GetAsync(path, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Field_styles_cover_every_form_element()
    {
        using var response = await app.Browser().GetAsync(AuthAssets.Url("auth.css"), Ct);
        var css = await response.Content.ReadAsStringAsync(Ct);
        var inline = Rules(css, "body.fields-inline");
        var floating = Rules(css, "body.fields-floating");

        foreach (var element in new[] { "label", ".password", "select", "textarea", ".hint", ".consent", ".check", ".row", ".links", ".captcha", ".pow-captcha" })
        {
            inline.ShouldContain(element, Case.Sensitive, $"fields-inline has no rule for {element}");
        }

        foreach (var element in new[] { "label", ".password", "select", "textarea" })
        {
            floating.ShouldContain(element, Case.Sensitive, $"fields-floating has no rule for {element}");
        }

        var small = css[css.IndexOf("@media (max-width: 599.98px)", StringComparison.Ordinal)..];
        small[..small.IndexOf("\n}", StringComparison.Ordinal)].ShouldContain("body.fields-inline");
    }

    // the selectors of every rule under the body class
    private static string Rules(string css, string body) =>
        string.Join('\n', System.Text.RegularExpressions.Regex.Matches(css, @"([^{}]+)\{").Select(m => m.Groups[1].Value).Where(s => s.Contains(body, StringComparison.Ordinal)));

    private static string Body(string html) => html[html.IndexOf("<body", StringComparison.Ordinal)..];

    private async Task<string> GetAsync(string path)
    {
        using var response = await app.Browser().GetAsync(path, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await response.Content.ReadAsStringAsync(Ct);
    }

    private ValueTask ForgetBrandingAsync() => app.App.Services.GetRequiredService<HybridCache>().RemoveAsync("coworkee:auth-branding", Ct);
}
