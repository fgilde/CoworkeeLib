using System.Text.Json;
using Coworkee.Contracts.Theming;
using Coworkee.Theming;

namespace Coworkee.AuthServer.Tests;

public sealed partial class SignInBlocksTests
{
    [Fact]
    public async Task The_video_plays_over_its_poster_and_rests_for_reduced_motion()
    {
        Options.Design = new SignInDesign { Layout = SignInLayouts.Card, BackgroundUrl = "https://media.test/poster.jpg", BackgroundVideoUrl = "https://media.test/bg.mp4" };

        using var response = await app.Browser().GetAsync("/Account/Login", Ct);
        var html = await response.Content.ReadAsStringAsync(Ct);

        html.ShouldContain("<img src=\"https://media.test/poster.jpg\" alt=\"\" />");
        // nothing loads or plays when the visitor asks for less motion
        html.ShouldContain("<video class=\"background-video\" autoplay muted loop playsinline aria-hidden=\"true\" data-testid=\"design-background-video\">"
            + "<source src=\"https://media.test/bg.mp4\" media=\"(prefers-reduced-motion: no-preference)\" /></video>");
        html.IndexOf("poster.jpg", StringComparison.Ordinal).ShouldBeLessThan(html.IndexOf("bg.mp4", StringComparison.Ordinal));
        html.ShouldContain("has-video");
        response.Headers.GetValues("Content-Security-Policy").Single().ShouldContain("media-src 'self' https://media.test;");
        var css = await (await app.Browser().GetAsync(AuthAssets.Url("auth.css"), Ct)).Content.ReadAsStringAsync(Ct);
        css.ShouldContain("@media (prefers-reduced-motion: reduce) { .page-background > .background-video { display: none; } }");
    }

    [Fact]
    public async Task A_video_over_a_fill_keeps_the_fill()
    {
        Options.Design = new SignInDesign { Layout = SignInLayouts.Card, PageFill = new SignInFill { Color = "#00b6ed" }, BackgroundVideoUrl = "/sign-in/bg.mp4" };

        var html = await GetAsync("/Account/Login");

        html.ShouldContain("--page-fill:#00b6ed");
        html.ShouldContain("data-testid=\"design-background-video\"");
        html.ShouldContain("src=\"/sign-in/bg.mp4\"");
    }

    [Fact]
    public async Task The_designs_logo_wins_over_the_themes()
    {
        var palette = JsonSerializer.SerializeToElement(new { Primary = "#123456" });
        var created = await OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId,
            new CreateTheme(new ThemeRequest("Logo", palette, palette, null, null, "<svg xmlns=\"http://www.w3.org/2000/svg\"></svg>", null)));
        (await OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId, new SetDefaultTheme(created.Value.Id))).IsSuccess.ShouldBeTrue();
        await ForgetBrandingAsync();
        (await GetAsync("/Account/Login")).ShouldContain("<img src=\"data:image/svg");

        Options.Design = new SignInDesign { Layout = SignInLayouts.Card, LogoUrl = "https://media.test/logo.svg" };

        var html = await GetAsync("/Account/Login");
        html.ShouldContain("<img src=\"https://media.test/logo.svg\" alt=\"\" />");
        html.ShouldNotContain("data:image/svg");
    }

    [Theory]
    [MemberData(nameof(Layouts))]
    public async Task The_logo_moves_to_the_top_left_and_the_card_shows_the_wordmark(string layout)
    {
        Options.Design = new SignInDesign { Layout = layout, LogoUrl = "/logo.svg", LogoPlacement = SignInLogoPlacement.PageTopLeft, CardLogoUrl = "/word.svg" };

        var html = await GetAsync("/Account/Login");

        html.IndexOf("data-testid=\"page-brand\"", StringComparison.Ordinal).ShouldBeLessThan(html.IndexOf("<main", StringComparison.Ordinal));
        html.ShouldNotContain("data-testid=\"brand\"");
        var panel = html[html.IndexOf("<main", StringComparison.Ordinal)..];
        panel.ShouldContain("<img class=\"card-logo\" src=\"/word.svg\" alt=\"\" data-testid=\"card-logo\" />");
        html.ShouldContain("logo-top-left");
    }

    [Fact]
    public async Task The_logo_at_the_top_left_stays_readable_over_a_background_video()
    {
        Options.Design = new SignInDesign { Layout = SignInLayouts.Card, LogoPlacement = SignInLogoPlacement.PageTopLeft, BackgroundVideoUrl = "/sign-in/bg.mp4" };

        var html = await GetAsync("/Account/Login");

        html.ShouldContain("has-video");
        // the brightness of an image or video is unknown: the app name is white with a shadow, as on the media panels
        var css = await (await app.Browser().GetAsync(AuthAssets.Url("auth.css"), Ct)).Content.ReadAsStringAsync(Ct);
        css.ShouldContain("body:is(.has-image, .has-video):not(.page-light) .page-brand { color: #fff; text-shadow:");
    }

    public static TheoryData<string> Layouts => [.. SignInLayouts.All];

    [Fact]
    public async Task A_card_logo_without_the_app_name_names_the_app()
    {
        Options.Design = new SignInDesign { Layout = SignInLayouts.Card, CardLogoUrl = "/word.svg", ShowAppName = false };

        var html = await GetAsync("/Account/Login");

        html.ShouldContain("data-testid=\"brand\"");
        html.ShouldContain("<img class=\"card-logo\" src=\"/word.svg\" alt=\"Coworkee\" data-testid=\"card-logo\" />");
    }

    [Fact]
    public async Task A_card_logo_for_dark_mode_comes_next_to_the_card_logo()
    {
        Options.Design = new SignInDesign { Layout = SignInLayouts.Card, CardLogoUrl = "/word.svg", CardLogoDarkUrl = "https://cdn.test/word-dark.svg" };

        using var response = await app.Browser().GetAsync("/Account/Login", Ct);
        var html = await response.Content.ReadAsStringAsync(Ct);

        html.ShouldContain("<img class=\"card-logo has-dark\" src=\"/word.svg\" alt=\"\" data-testid=\"card-logo\" />");
        html.ShouldContain("<img class=\"card-logo dark\" src=\"https://cdn.test/word-dark.svg\" alt=\"\" data-testid=\"card-logo-dark\" />");
        response.Headers.GetValues("Content-Security-Policy").Single().ShouldContain("https://cdn.test");
    }

    [Fact]
    public async Task A_card_logo_for_dark_mode_alone_shows_nothing()
    {
        Options.Design = new SignInDesign { Layout = SignInLayouts.Card, CardLogoDarkUrl = "/word-dark.svg" };

        (await GetAsync("/Account/Login")).ShouldNotContain("card-logo");
    }

    [Fact]
    public async Task Providers_below_follow_the_password_form()
    {
        Options.Design = new SignInDesign { Layout = SignInLayouts.Card, ProviderPlacement = SignInProviderPlacement.Below };

        var html = await GetAsync("/Account/Login");

        var password = html.IndexOf("data-sign-in=\"password\"", StringComparison.Ordinal);
        var divider = html.IndexOf("<p class=\"divider below\">Or sign in with</p>", StringComparison.Ordinal);
        var external = html.IndexOf("class=\"external\"", StringComparison.Ordinal);
        password.ShouldBeGreaterThan(0);
        divider.ShouldBeGreaterThan(password);
        external.ShouldBeGreaterThan(divider);
        html.ShouldNotContain("or with your password");
    }

    [Fact]
    public async Task Providers_above_are_todays_order()
    {
        Options.Design = new SignInDesign { Layout = SignInLayouts.Card, ProviderPlacement = SignInProviderPlacement.Above };

        Pins.ShouldMatch(Pins.Normalize(await GetAsync("/Account/Login")), "card-login.html");
    }

    public static TheoryData<string> HostileAddresses => ["video-data", "video-script", "video-image", "card-logo", "card-logo-dark", "logo"];

    [Theory]
    [MemberData(nameof(HostileAddresses))]
    public async Task Hostile_addresses_never_reach_the_page(string value)
    {
        Options.Design = value switch
        {
            "video-data" => new SignInDesign { Layout = SignInLayouts.Card, BackgroundVideoUrl = "data:video/mp4;base64,AA" },
            "video-script" => new SignInDesign { Layout = SignInLayouts.Card, BackgroundVideoUrl = "javascript:x" },
            "video-image" => new SignInDesign { Layout = SignInLayouts.Card, BackgroundVideoUrl = "https://x.test/a.jpg" },
            "card-logo" => new SignInDesign { Layout = SignInLayouts.Card, CardLogoUrl = "//evil.test/x.svg" },
            "card-logo-dark" => new SignInDesign { Layout = SignInLayouts.Card, CardLogoUrl = "//evil.test/x.svg", CardLogoDarkUrl = "javascript:evil" },
            _ => new SignInDesign { Layout = SignInLayouts.Card, LogoUrl = "\\evil" },
        };

        var html = await GetAsync("/Account/Login");

        html.ShouldNotContain("design-background-video");
        html.ShouldNotContain("card-logo");
        html.ShouldNotContain("evil");
        Pins.ShouldMatch(Pins.Normalize(html), "card-login.html");
    }
}
