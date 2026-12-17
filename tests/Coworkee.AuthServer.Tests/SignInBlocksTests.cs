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

    // browsers load a font of another origin only with CORS, which public file links do not send: the auth server serves a configured one itself
    [Fact]
    public async Task A_configured_own_font_wins_and_comes_from_the_auth_server()
    {
        Options.Design = new SignInDesign { Layout = SignInLayouts.Card, Font = "Montserrat", FontUrl = "https://files.test/brand.woff2" };

        using var response = await app.Browser().GetAsync("/Account/Login", Ct);
        var html = await response.Content.ReadAsStringAsync(Ct);

        html.ShouldContain("font-family:\"SignInFont\"");
        html.ShouldContain("--font:\"SignInFont\",system-ui,sans-serif");
        html.ShouldNotContain("font-family:\"Montserrat\"");
        html.ShouldNotContain("https://files.test");
        response.Headers.GetValues("Content-Security-Policy").Single().ShouldNotContain("font-src");
        var file = html[(html.IndexOf("url(\"", StringComparison.Ordinal) + 5)..];
        file = file[..file.IndexOf('"', StringComparison.Ordinal)];
        file.ShouldStartWith(AuthAssets.BasePath + "/fonts/own/");
        file.ShouldEndWith(".woff2");
        html.ShouldContain($"url(\"{file}\") format(\"woff2\")");

        for (var i = 0; i < 2; i++)
        {
            using var font = await app.Browser().GetAsync(file, Ct);
            font.StatusCode.ShouldBe(HttpStatusCode.OK);
            font.Content.Headers.ContentType!.MediaType.ShouldBe("font/woff2");
            (await font.Content.ReadAsByteArrayAsync(Ct)).ShouldBe("wOF2font"u8.ToArray());
        }

        // fetched once, then kept
        app.FontHttp.Requests.Select(r => r.Url.ToString()).ShouldBe(["https://files.test/brand.woff2"]);
    }

    [Fact]
    public async Task A_named_designs_own_font_is_served_as_well()
    {
        Options.Design = new SignInDesign
        {
            ActiveDesign = "night", Designs = [new NamedSignInDesign { Key = "night", Name = "Night", FontUrl = "https://files.test/night.ttf" }],
        };

        var html = await GetAsync("/Account/Login");
        var file = html[(html.IndexOf(AuthAssets.BasePath + "/fonts/own/", StringComparison.Ordinal))..];
        file = file[..file.IndexOf('"', StringComparison.Ordinal)];
        app.FontHttp.Respond = () => new(HttpStatusCode.OK) { Content = new ByteArrayContent([0, 1, 0, 0, 7]) };

        using var font = await app.Browser().GetAsync(file, Ct);

        html.ShouldContain("format(\"truetype\")");
        font.StatusCode.ShouldBe(HttpStatusCode.OK);
        font.Content.Headers.ContentType!.MediaType.ShouldBe("font/ttf");
    }

    // no open proxy: only the font of a configured design, only a font file
    [Fact]
    public async Task The_auth_server_fetches_no_other_address_and_no_other_file()
    {
        Options.Design = new SignInDesign { Layout = SignInLayouts.Card, FontUrl = "https://files.test/fake.woff2" };
        var html = await GetAsync("/Account/Login");
        var file = html[(html.IndexOf(AuthAssets.BasePath + "/fonts/own/", StringComparison.Ordinal))..];
        file = file[..file.IndexOf('"', StringComparison.Ordinal)];
        app.FontHttp.Respond = () => new(HttpStatusCode.OK) { Content = new StringContent("<html>not a font</html>") };

        using var fake = await app.Browser().GetAsync(file, Ct);
        using var other = await app.Browser().GetAsync(AuthAssets.BasePath + "/fonts/own/" + SignInOwnFont.FileName("https://files.test/other.woff2"), Ct);

        fake.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        other.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        app.FontHttp.Requests.Select(r => r.Url.ToString()).ShouldBe(["https://files.test/fake.woff2"]);
        app.Warnings.Messages.ShouldContain(m => m.Contains("https://files.test/fake.woff2", StringComparison.Ordinal) && m.Contains("not a woff2", StringComparison.Ordinal));
    }

    // an unsaved font in the preview is no configured one: the page names its address, and its origin joins font-src
    [Fact]
    public async Task An_unsaved_own_font_in_the_preview_keeps_its_address()
    {
        var design = Uri.EscapeDataString("""{"layout":"Card","fontUrl":"https://files.test/new.woff2"}""");
        using var request = new HttpRequestMessage(HttpMethod.Get, SignInPreview.Path + "?design=" + design);
        request.Headers.Add("Sec-Fetch-Dest", "iframe");

        using var response = await app.Browser().SendAsync(request, Ct);
        var html = await response.Content.ReadAsStringAsync(Ct);

        html.ShouldContain("url(\"https://files.test/new.woff2\") format(\"woff2\")");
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

    [Theory]
    [InlineData(520, "--card-width:520px")]
    [InlineData(200, "--card-width:360px")]
    [InlineData(4000, "--card-width:760px")]
    public async Task A_card_width_reaches_the_page_within_its_range(int width, string variable)
    {
        Options.Design = new SignInDesign { Layout = SignInLayouts.Card, CardWidth = width };

        Body(await GetAsync("/Account/Login")).ShouldContain($"style=\"{variable}\"");
    }

    [Fact]
    public async Task A_design_without_a_card_width_keeps_the_width_of_its_layout_and_wide_pages_keep_theirs()
    {
        Options.Design = new SignInDesign { Layout = SignInLayouts.Card };

        Body(await GetAsync("/Account/Login")).ShouldNotContain("--card-width");
        var css = await GetAsync(AuthAssets.Url("auth.css"));
        css.ShouldContain(".panel { width: min(var(--card-width, 420px), 100%); }");
        css.ShouldContain(".stack { position: relative; width: min(var(--card-width, 440px), 100%);");
        css.ShouldContain("width: min(var(--card-width, 480px), 100%); min-height: calc(100vh - 48px);");
        css.ShouldContain(".panel.minimal { width: min(var(--card-width, 380px), 100%);");
        css.ShouldContain(".panel.wide { width: min(760px, 100%); }");
        css.ShouldContain(".spotlight > .sheet.wide { width: min(760px, 100%); }");
        css.ShouldContain(".stack.wide { width: min(760px, 100%); }");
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

    [Fact]
    public async Task A_dark_accent_gets_a_readable_text_color_for_dark_mode()
    {
        Options.Design = new SignInDesign { Layout = SignInLayouts.Card, Accent = "#002c61" };

        Body(await GetAsync("/Account/Login")).ShouldContain($"--signal-dark-text:{Coworkee.Contracts.Theming.SignInAccent.ReadableOnDark("#002c61")}");
        using var response = await app.Browser().GetAsync(AuthAssets.Url("auth.css"), Ct);
        var css = await response.Content.ReadAsStringAsync(Ct);
        // links and text use it in dark mode, buttons keep the accent as their fill
        css.ShouldContain(":root[data-mode=dark] body { --signal-text: var(--signal-dark-text, var(--signal)); }");
        css.ShouldContain("a { color: var(--signal-text); }");
        css.ShouldContain("button { width: 100%; padding: 12px; background: var(--signal); color: var(--on-signal);");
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

    public static TheoryData<string> Hostile => ["accent", "font", "font-url-script", "font-url-exe", "font-url-http", "field-style", "corners"];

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
            "font-url-http" => new SignInDesign { Layout = SignInLayouts.Card, FontUrl = "http://x.test/a.woff2" },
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
