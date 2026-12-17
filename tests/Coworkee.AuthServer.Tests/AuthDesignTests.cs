using System.Net;
using System.Text.Json;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Theming;
using Coworkee.Settings;
using Coworkee.Theming;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.AuthServer.Tests;

public sealed class AuthDesignTests(AuthApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;

    private AuthServerOptions Options => app.App.Services.GetRequiredService<IOptionsMonitor<AuthServerOptions>>().CurrentValue;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _setup = await app.SetupAsync();
        await ForgetBrandingAsync();
    }

    public async ValueTask DisposeAsync()
    {
        (await OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId, new ResetAppConfiguration(SignInDesign.Section))).IsSuccess.ShouldBeTrue();
        Options.Design = new SignInDesign();
        await ForgetBrandingAsync();
    }

    [Fact]
    public async Task The_account_pages_slide_by_default_with_the_theme_colors_font_and_radius_and_load_their_assets()
    {
        var html = await GetAsync("/Account/Login");

        html.ShouldContain("data-design=\"slide\"");
        html.ShouldContain("class=\"layout-slide\"");
        html.ShouldContain("--radius:14px;");
        html.ShouldContain("--font:\"Segoe UI\", Tahoma");
        html.ShouldContain(":root[data-mode=dark]{");
        html.ShouldContain($"/auth-assets/auth.js?v={AuthAssets.Version}");
        html.ShouldContain("data-sign-in=\"password\"");

        using var script = await app.Browser().GetAsync(AuthAssets.Url("auth.js"), Ct);
        script.StatusCode.ShouldBe(HttpStatusCode.OK);
        script.Content.Headers.ContentType!.MediaType.ShouldBe("text/javascript");
        (await app.Browser().GetAsync(AuthAssets.Url("auth.css"), Ct)).Content.Headers.ContentType!.MediaType.ShouldBe("text/css");
        (await app.Browser().GetAsync("/auth-assets/other.js", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_color_mode_setting_fixes_light_or_dark()
    {
        (await GetAsync("/Account/Login")).ShouldContain("data-mode=\"system\"");

        await app.SetSettingAsync(ThemeSettings.Mode, "dark");
        await app.App.Services.GetRequiredService<HybridCache>().RemoveByTagAsync("coworkee:settings", Ct);

        (await GetAsync("/Account/Login")).ShouldContain("data-mode=\"dark\"");
    }

    [Fact]
    public async Task The_configuration_chooses_the_split_layout_with_its_image_on_the_right()
    {
        Options.Design = new SignInDesign { Layout = SignInLayouts.Split, MediaUrl = "/media/welcome.jpg", MediaSide = SignInMediaSide.Right };

        var html = await GetAsync("/Account/ForgotPassword");

        html.ShouldContain("class=\"split media-right\"");
        html.ShouldContain("<img src=\"/media/welcome.jpg\"");
    }

    [Fact]
    public async Task Administrators_change_the_design_for_the_whole_installation_and_the_slide_panel_changes_sides_for_the_registration()
    {
        await app.SetSettingAsync("Account.AllowRegistration", "true");
        await app.App.Services.GetRequiredService<HybridCache>().RemoveByTagAsync("coworkee:settings", Ct);
        await UseThemeAsync();
        var saved = await OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId, new SaveAppConfiguration(SignInDesign.Section,
            JsonSerializer.SerializeToElement(new SignInDesign { Layout = "Slide", MediaUrl = "https://media.test/welcome.mp4", MediaSide = SignInMediaSide.Left })));
        saved.IsSuccess.ShouldBeTrue();

        using var response = await app.Browser().GetAsync("/Account/Login", Ct);
        var login = await response.Content.ReadAsStringAsync(Ct);
        var register = await GetAsync("/Account/Register");

        login.ShouldContain("class=\"slide media-left");
        login.ShouldContain("<video src=\"https://media.test/welcome.mp4\"");
        login.ShouldContain("data-testid=\"slide-register\"");
        response.Headers.GetValues("Content-Security-Policy").Single().ShouldContain("media-src 'self' https://media.test;");
        register.ShouldContain("class=\"slide media-right");
        register.ShouldContain("data-testid=\"slide-sign-in\"");
        saved.Value.Values.GetProperty("mediaSide").GetString().ShouldBe("Left");
    }

    [Theory]
    [InlineData(SignInLayouts.Card, "https://media.test/sky.webm", 40)]
    [InlineData(SignInLayouts.Split, "https://media.test/sky.jpg", null)]
    [InlineData(SignInLayouts.Slide, "https://media.test/sky.jpg", 200)]
    [InlineData(SignInLayouts.Spotlight, "https://media.test/sky.jpg", 20)]
    [InlineData(SignInLayouts.Poster, "https://media.test/sky.webm", 50)]
    [InlineData(SignInLayouts.Stack, "https://media.test/sky.jpg", 30)]
    [InlineData(SignInLayouts.Minimal, "https://media.test/sky.webm", null)]
    public async Task The_page_background_lies_behind_every_layout_independent_of_the_panel_media(string layout, string background, int? dim)
    {
        Options.Design = new SignInDesign { Layout = layout, MediaUrl = "/media/welcome.jpg", BackgroundUrl = background, BackgroundDim = dim };

        using var response = await app.Browser().GetAsync("/Account/Login", Ct);
        var html = await response.Content.ReadAsStringAsync(Ct);

        html.ShouldContain($"class=\"layout-{layout.ToLowerInvariant()} has-background has-image\"");
        // only the layouts with the option darken it
        html.ShouldContain($"style=\"--dim:{(SignInLayoutOptions.For(layout).Dim ? Math.Clamp(dim ?? 0, 0, 90) : 0)}%\" data-testid=\"design-background\"");
        html.ShouldContain(background.EndsWith(".webm", StringComparison.Ordinal)
            ? $"<video src=\"{background}\" autoplay muted loop playsinline></video>"
            : $"<img src=\"{background}\" alt=\"\" />");
        if (SignInLayoutOptions.For(layout).PanelBackground is not null)
        {
            html.ShouldContain("<img src=\"/media/welcome.jpg\" alt=\"\" data-testid=\"design-media\"");
        }
        else
        {
            // card, spotlight and minimal have no second background
            html.ShouldNotContain("data-testid=\"design-media\"");
        }

        var policy = response.Headers.GetValues("Content-Security-Policy").Single();
        policy.ShouldContain("img-src 'self' data: https://media.test");
        policy.ShouldContain("media-src 'self' https://media.test;");
        policy.ShouldContain("frame-ancestors 'none'");
    }

    [Fact]
    public async Task A_stored_design_without_the_page_background_looks_as_before()
    {
        var saved = await OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId, new SaveAppConfiguration(SignInDesign.Section,
            JsonDocument.Parse("""{"layout":"Split","mediaUrl":"/media/welcome.jpg"}""").RootElement));
        saved.IsSuccess.ShouldBeTrue();

        var html = await GetAsync("/Account/Login");

        html.ShouldContain("class=\"layout-split\"");
        html.ShouldContain("class=\"split media-left\"");
        html.ShouldNotContain("design-background");
        // nor the texts and the app name, which came later
        html.ShouldContain("<h1>Sign in</h1>");
        html.ShouldNotContain("sign-in-subtitle");
        html.ShouldNotContain("sign-in-notice");
        html.ShouldContain($"<span>{Options.DisplayName}</span>");
    }

    [Fact]
    public async Task Own_texts_show_on_the_sign_in_page_in_the_visitors_language_as_plain_text()
    {
        var saved = await OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId, new SaveAppConfiguration(SignInDesign.Section, JsonSerializer.SerializeToElement(new SignInDesign
        {
            Texts = new SignInTexts
            {
                Title = "Welcome <b>aboard</b>",
                Titles = { ["de"] = "Willkommen" },
                Subtitle = "Sign in with your company account",
                Notice = "Maintenance tonight\n<script>alert(1)</script>",
            },
        })));
        saved.IsSuccess.ShouldBeTrue();

        var english = await GetAsync("/Account/Login?ui-culture=en");
        var german = await GetAsync("/Account/Login?ui-culture=de-AT");

        english.ShouldContain("<h1>Welcome &lt;b&gt;aboard&lt;/b&gt;</h1>");
        english.ShouldContain("<p class=\"subtitle\" data-testid=\"sign-in-subtitle\">Sign in with your company account</p>");
        english.ShouldContain("Maintenance tonight&#xA;&lt;script&gt;alert(1)&lt;/script&gt;"); // the notice keeps its line break (white-space: pre-line)
        english.ShouldNotContain("<script>alert(1)");
        german.ShouldContain("<h1>Willkommen</h1>");
        german.ShouldContain("data-testid=\"sign-in-notice\"");
        // the other account pages keep their headings
        (await GetAsync("/Account/ForgotPassword")).ShouldNotContain("aboard");
    }

    [Theory]
    [InlineData(SignInLayouts.Card)]
    [InlineData(SignInLayouts.Split)]
    [InlineData(SignInLayouts.Slide)]
    [InlineData(SignInLayouts.Spotlight)]
    [InlineData(SignInLayouts.Poster)]
    [InlineData(SignInLayouts.Stack)]
    [InlineData(SignInLayouts.Minimal)]
    public async Task Every_layout_shows_the_captcha_inside_the_password_form(string layout)
    {
        await Captchas.UseAsync(app, _setup, Coworkee.Contracts.Captcha.CaptchaSettings.SignIn, Coworkee.Contracts.Captcha.CaptchaProviderType.ReCaptchaV2);
        Options.Design = new SignInDesign { Layout = layout };

        var html = await GetAsync("/Account/Login");

        html.ShouldContain($"data-design=\"{layout.ToLowerInvariant()}\"");
        var form = html[html.IndexOf("data-sign-in=\"password\"", StringComparison.Ordinal)..];
        form.IndexOf("class=\"g-recaptcha\" data-sitekey=\"site-key-1\"", StringComparison.Ordinal).ShouldBeInRange(0, form.IndexOf("<button type=\"submit\"", StringComparison.Ordinal));
        html.ShouldContain("<script src=\"https://www.google.com/recaptcha/api.js?hl=en\" defer></script>");
    }

    [Theory]
    [InlineData("light")]
    [InlineData("dark")]
    [InlineData("system")]
    public async Task The_captcha_follows_the_color_mode(string mode)
    {
        await Captchas.UseAsync(app, _setup, Coworkee.Contracts.Captcha.CaptchaSettings.SignIn, Coworkee.Contracts.Captcha.CaptchaProviderType.Turnstile);
        await Captchas.SetAsync(app, ThemeSettings.Mode, mode);

        var widget = System.Text.RegularExpressions.Regex.Match(await GetAsync("/Account/Login"), "<div class=\"cf-turnstile\"[^>]*>").Value;

        widget.ShouldContain("data-action=\"login\"");
        // "system": auth.js picks light or dark from the system preference, like the page's colors
        widget.ShouldContain($"data-theme=\"{mode}\"");
    }

    [Theory]
    [InlineData(SignInLayouts.Card)]
    [InlineData(SignInLayouts.Split)]
    [InlineData(SignInLayouts.Slide)]
    [InlineData(SignInLayouts.Spotlight)]
    [InlineData(SignInLayouts.Poster)]
    [InlineData(SignInLayouts.Stack)]
    [InlineData(SignInLayouts.Minimal)]
    public async Task Without_the_app_name_the_logo_stands_alone_in_every_layout(string layout)
    {
        Options.Design = new SignInDesign { Layout = layout, ShowAppName = false };

        var html = await GetAsync("/Account/Login");

        html.ShouldNotContain($"<span>{Options.DisplayName}</span>");
        html.ShouldNotContain($"{Options.DisplayName}</h2>");
        html.ShouldContain("data-testid=\"brand\"");
    }

    [Fact]
    public async Task Saving_the_app_settings_keeps_the_sign_in_design_inside_their_section()
    {
        (await OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId, new SaveAppConfiguration(SignInDesign.Section,
            JsonSerializer.SerializeToElement(new SignInDesign { Layout = SignInLayouts.Split, Texts = new SignInTexts { Title = "Kept" } })))).IsSuccess.ShouldBeTrue();
        var settings = await OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId, new GetAppConfiguration(Contracts.Settings.CoworkeeAppSettings.Section));

        var saved = await OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId, new SaveAppConfiguration(Contracts.Settings.CoworkeeAppSettings.Section, settings.Value.Values));

        saved.IsSuccess.ShouldBeTrue();
        saved.Value.ChangedKeys.ShouldNotContain(k => k.StartsWith(SignInDesign.Section, StringComparison.OrdinalIgnoreCase));
        var design = await OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId, new GetAppConfiguration(SignInDesign.Section));
        design.Value.Values.GetProperty("layout").GetString().ShouldBe(SignInLayouts.Split);
        design.Value.Values.GetProperty("texts").GetProperty("title").GetString().ShouldBe("Kept");
    }

    [Fact]
    public async Task The_preview_renders_the_real_sign_in_page_with_an_unsaved_design_only_inside_a_frame_of_a_client()
    {
        Options.Design = new SignInDesign { Layout = SignInLayouts.Card };
        var design = Uri.EscapeDataString("""{"layout":"Slide","mediaSide":"Left","backgroundUrl":"https://media.test/sky.jpg","backgroundDim":30}""");
        using var request = new HttpRequestMessage(HttpMethod.Get, SignInPreview.Path + "?design=" + design);
        request.Headers.Add("Sec-Fetch-Dest", "iframe");

        using var response = await app.Browser().SendAsync(request, Ct);
        var html = await response.Content.ReadAsStringAsync(Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        html.ShouldContain("class=\"slide media-left");
        html.ShouldContain("data-sign-in=\"password\"");
        html.ShouldContain("<img src=\"https://media.test/sky.jpg\" alt=\"\" />");
        html.ShouldContain("--dim:30%");
        response.Headers.Contains("X-Frame-Options").ShouldBeFalse();
        var policy = response.Headers.GetValues("Content-Security-Policy").Single();
        policy.ShouldContain("frame-ancestors https://client.test");
        policy.ShouldContain("img-src 'self' data: https://media.test");
        // the saved design is untouched and links keep the sign-in address
        (await GetAsync("/Account/Login")).ShouldContain("data-design=\"card\"");
        (await GetAsync("/Account/ForgotPassword")).ShouldNotContain(SignInPreview.Path);
    }

    [Theory]
    [InlineData("GET", null, "{\"layout\":\"Card\"}", SignInPreview.Path)]
    [InlineData("GET", "document", "{\"layout\":\"Card\"}", SignInPreview.Path)]
    [InlineData("POST", "iframe", "{\"layout\":\"Card\"}", SignInPreview.Path)]
    [InlineData("GET", "iframe", "not json", SignInPreview.Path)]
    [InlineData("GET", "iframe", "", SignInPreview.Path)]
    [InlineData("GET", null, "{\"layout\":\"Card\"}", SignInPreview.RegisterPath)]
    [InlineData("POST", "iframe", "{\"layout\":\"Card\"}", SignInPreview.RegisterPath)]
    [InlineData("GET", "document", "{\"layout\":\"Card\"}", SignInPreview.ForgotPasswordPath)]
    [InlineData("POST", "iframe", "{\"layout\":\"Card\"}", SignInPreview.ForgotPasswordPath)]
    public async Task The_preview_answers_nothing_to_links_posts_and_broken_designs(string method, string? destination, string design, string path)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), path + "?design=" + Uri.EscapeDataString(design));
        if (destination is not null)
        {
            request.Headers.Add("Sec-Fetch-Dest", destination);
        }

        using var response = await app.Browser().SendAsync(request, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_stored_glass_design_shows_a_frosted_card_over_its_media_as_page_background()
    {
        var saved = await OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId, new SaveAppConfiguration(SignInDesign.Section,
            JsonDocument.Parse("""{"layout":"Glass","mediaUrl":"https://media.test/sea.mp4"}""").RootElement));
        saved.IsSuccess.ShouldBeTrue();

        using var response = await app.Browser().GetAsync("/Account/Login", Ct);
        var html = await response.Content.ReadAsStringAsync(Ct);

        html.ShouldContain("class=\"layout-card has-background has-image surface-glass\"");
        html.ShouldContain("<main class=\"panel glass\" data-design=\"card\">");
        html.ShouldContain("<video src=\"https://media.test/sea.mp4\" autoplay muted loop playsinline></video>");
        html.ShouldContain("data-sign-in=\"password\"");
        response.Headers.GetValues("Content-Security-Policy").Single().ShouldContain("media-src 'self' https://media.test;");
        (await GetAsync("/Account/ForgotPassword")).ShouldContain("data-design=\"card\"");
    }

    [Theory]
    [InlineData("""{"layout":"Aurora"}""")]
    [InlineData("""{"layout":"Card","animation":"Aurora"}""")]
    public async Task The_aurora_lays_color_fields_behind_the_card_also_for_the_registration_and_a_stored_aurora_design_is_that_card(string design)
    {
        await app.SetSettingAsync("Account.AllowRegistration", "true");
        await app.App.Services.GetRequiredService<HybridCache>().RemoveByTagAsync("coworkee:settings", Ct);
        Options.Design = JsonSerializer.Deserialize<SignInDesign>(design, JsonSerializerOptions.Web)!;

        var login = await GetAsync("/Account/Login");
        var register = await GetAsync("/Account/Register");

        login.ShouldContain("class=\"layout-card with-aurora\"");
        login.ShouldContain("<div class=\"aurora\" aria-hidden=\"true\" data-testid=\"design-aurora\"><span></span><span></span><span></span></div>");
        login.ShouldContain("data-design=\"card\"");
        register.ShouldContain("data-testid=\"design-aurora\"");
    }

    [Fact]
    public void A_former_layout_name_stays_so_an_own_view_of_that_name_still_wins()
    {
        // the app's Pages/_DesignGlass.cshtml would be found first; without one the card shows, with the glass surface
        var branding = new AuthBranding("App", null, null, AuthBrandingProvider.Checked(new SignInDesign { Layout = "Glass" }));

        branding.Layout.ShouldBe("Glass");
        branding.GlassSurface.ShouldBeTrue();
        branding.Options.ShouldBe(SignInLayoutOptions.For(SignInLayouts.Card));
    }

    [Theory]
    [InlineData(SignInLayouts.Spotlight, "class=\"spotlight panel-right\"", "<main class=\"panel sheet\">")]
    [InlineData(SignInLayouts.Poster, "class=\"poster poster-left\"", "<p class=\"poster-claim\" data-testid=\"poster-claim\">Ship faster</p>")]
    [InlineData(SignInLayouts.Stack, "class=\"stack\" data-design=\"stack\"", "<span class=\"stack-card back-2\" aria-hidden=\"true\"></span>")]
    [InlineData(SignInLayouts.Minimal, "class=\"panel minimal logo-medium\" data-design=\"minimal\"", "data-testid=\"brand\"")]
    public async Task Every_new_layout_has_its_own_page(string layout, string container, string part)
    {
        Options.Design = new SignInDesign { Layout = layout, Texts = new SignInTexts { Title = "Ship faster" } };

        var html = await GetAsync("/Account/Login");

        html.ShouldContain($"class=\"layout-{layout.ToLowerInvariant()}\"");
        html.ShouldContain($"data-design=\"{layout.ToLowerInvariant()}\"");
        html.ShouldContain(container);
        html.ShouldContain(part);
        html.ShouldContain("data-sign-in=\"password\"");
    }

    [Fact]
    public async Task The_layouts_options_reach_the_page_and_what_a_layout_does_not_show_stays_out()
    {
        Options.Design = new SignInDesign { Layout = SignInLayouts.Spotlight, Surface = SignInSurface.Glass, MediaSide = SignInMediaSide.Left };
        var spotlight = await GetAsync("/Account/Login");
        Options.Design = new SignInDesign { Layout = SignInLayouts.Stack, Tilt = 40 };
        var stack = await GetAsync("/Account/Login");
        Options.Design = new SignInDesign { Layout = SignInLayouts.Minimal, LogoSize = SignInLogoSize.Large, Tilt = 9, Surface = SignInSurface.Glass };
        var minimal = await GetAsync("/Account/Login");

        spotlight.ShouldContain("class=\"spotlight panel-left\"");
        spotlight.ShouldContain("<main class=\"panel sheet glass\">");
        stack.ShouldContain("style=\"--tilt:12deg\"");
        minimal.ShouldContain("class=\"panel minimal logo-large\"");
        minimal.ShouldNotContain("--tilt");
        minimal.ShouldNotContain("surface-glass");
    }

    [Fact]
    public async Task The_stack_flips_for_the_registration()
    {
        await app.SetSettingAsync("Account.AllowRegistration", "true");
        await app.App.Services.GetRequiredService<HybridCache>().RemoveByTagAsync("coworkee:settings", Ct);
        Options.Design = new SignInDesign { Layout = SignInLayouts.Stack, MediaUrl = "/media/cards.jpg" };

        var login = await GetAsync("/Account/Login");
        var register = await GetAsync("/Account/Register");

        login.ShouldContain("<div class=\"stack\" data-design=\"stack\">");
        register.ShouldContain("<div class=\"stack flipped\" data-design=\"stack\">");
        login.ShouldContain("<span class=\"stack-card back-1 has-media\" aria-hidden=\"true\">");
        login.ShouldContain("<img src=\"/media/cards.jpg\" alt=\"\" data-testid=\"design-media\" />");
    }

    [Fact]
    public async Task Fills_become_css_variables_with_theme_colors_and_text_that_follows_their_brightness()
    {
        Options.Design = new SignInDesign
        {
            Layout = SignInLayouts.Slide,
            PageFill = new SignInFill { Color = "#101820" },
            PanelFill = new SignInFill
            {
                Gradient = new SignInGradient
                {
                    Kind = SignInGradientKind.Linear, Angle = 90, Animated = true,
                    Stops = [new() { Color = "#ffffff", Position = 100 }, new() { Color = "Primary", Position = 0 }],
                },
            },
        };

        var html = await GetAsync("/Account/Login");

        html.ShouldContain("style=\"--page-fill:#101820;--panel-fill:linear-gradient(90deg, var(--signal) 0%, #ffffff 100%)\"");
        // the panel's only known color is white: dark text
        html.ShouldContain("class=\"layout-slide has-background panel-fill-animated page-dark panel-light\"");
        html.ShouldContain("<div class=\"page-background\" aria-hidden=\"true\" style=\"--dim:0%\" data-testid=\"design-background\">");
    }

    [Fact]
    public async Task A_file_wins_over_the_fill_of_the_same_background()
    {
        Options.Design = new SignInDesign
        {
            Layout = SignInLayouts.Split, BackgroundUrl = "/media/sky.jpg", PageFill = new SignInFill { Color = "#123456" },
            MediaUrl = "/media/side.jpg", PanelFill = new SignInFill { Color = "#654321" },
        };

        var html = await GetAsync("/Account/Login");

        html.ShouldNotContain("--page-fill");
        html.ShouldNotContain("--panel-fill");
        html.ShouldContain("<img src=\"/media/sky.jpg\" alt=\"\" />");
    }

    [Fact]
    public async Task The_aurora_drifts_in_the_colors_of_the_page_fill()
    {
        Options.Design = new SignInDesign
        {
            Layout = SignInLayouts.Minimal, Animation = SignInAnimation.Aurora,
            PageFill = new SignInFill { Gradient = new SignInGradient { Stops = [new() { Color = "#ff0000", Position = 0 }, new() { Color = "#00ff00", Position = 50 }, new() { Color = "tertiary", Position = 100 }] } },
        };

        var html = await GetAsync("/Account/Login");

        html.ShouldContain("--aurora-1:#ff0000;--aurora-2:#00ff00;--aurora-3:var(--tertiary)");
        html.ShouldContain("data-testid=\"design-aurora\"");
    }

    [Theory]
    [InlineData("red;}body{display:none")]
    [InlineData("url(https://evil.test/x.png)")]
    [InlineData("expression(alert(1))")]
    [InlineData("rgb(1,2,3);background:url(https://evil.test/x)")]
    [InlineData("var(--x)")]
    [InlineData("#12345g")]
    [InlineData("\"><script>alert(1)</script>")]
    public async Task Hostile_fill_colors_never_reach_the_page(string color)
    {
        var design = Uri.EscapeDataString(JsonSerializer.Serialize(new SignInDesign
        {
            Layout = SignInLayouts.Slide,
            PageFill = new SignInFill { Color = color },
            PanelFill = new SignInFill { Gradient = new SignInGradient { Stops = [new() { Color = color, Position = 0 }, new() { Color = color, Position = 100 }] } },
        }, JsonSerializerOptions.Web));
        using var request = new HttpRequestMessage(HttpMethod.Get, SignInPreview.Path + "?design=" + design);
        request.Headers.Add("Sec-Fetch-Dest", "iframe");

        using var response = await app.Browser().SendAsync(request, Ct);
        var html = await response.Content.ReadAsStringAsync(Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        html.ShouldNotContain("--page-fill");
        html.ShouldNotContain("--panel-fill");
        html.ShouldNotContain("evil.test");
        html.ShouldNotContain("<script>alert(1)");
        html.ShouldNotContain("display:none");
    }

    [Fact]
    public void Checking_clamps_the_numbers_and_drops_unknown_enum_values()
    {
        var design = AuthBrandingProvider.Checked(new SignInDesign
        {
            Tilt = -4, Surface = (SignInSurface)7, Animation = (SignInAnimation)9, LogoSize = (SignInLogoSize)5, MediaSide = (SignInMediaSide)3,
            PageFill = new SignInFill { Gradient = new SignInGradient { Kind = (SignInGradientKind)8, Angle = -30, Stops = [new() { Color = "#000", Position = -20 }, new() { Color = "#fff", Position = 400 }] } },
        });

        design.Tilt.ShouldBe(0);
        design.Surface.ShouldBeNull();
        design.Animation.ShouldBeNull();
        design.LogoSize.ShouldBeNull();
        design.MediaSide.ShouldBeNull();
        design.PageFill!.Gradient!.Kind.ShouldBe(SignInGradientKind.Linear);
        design.PageFill.Gradient.Angle.ShouldBe(330);
        design.PageFill.Gradient.Stops.Select(s => s.Position).ShouldBe([0, 100]);
    }

    [Fact]
    public async Task The_style_sheet_has_every_layout_without_motion_for_those_who_ask()
    {
        var css = await GetAsync(AuthAssets.Url("auth.css"));

        css.ShouldContain("backdrop-filter: blur(22px) saturate(160%)");
        css.ShouldContain("@supports not ((backdrop-filter: blur(1px)) or (-webkit-backdrop-filter: blur(1px)))");
        css.ShouldContain(".aurora span:nth-child(3) { background: var(--aurora-3, var(--tertiary));");
        css.ShouldContain("::view-transition-old(*), ::view-transition-new(*) { animation: none !important;");
        foreach (var layout in SignInLayouts.All)
        {
            css.ShouldContain($"/* {layout}");
        }

        css.ShouldContain("@keyframes sheet-up");
        css.ShouldContain("::view-transition-new(account-stack)");
        css.ShouldContain("body.page-fill-animated .page-background");
    }

    [Fact]
    public async Task The_default_theme_shows_the_named_design_it_names_with_the_texts_of_the_default_design()
    {
        Options.Design = new SignInDesign
        {
            Layout = SignInLayouts.Card,
            Texts = new SignInTexts { Title = "Hello" },
            Designs = [new NamedSignInDesign { Key = "night", Name = "Night", Layout = SignInLayouts.Minimal }],
        };
        await CreateThemeAsync("Night", "night", makeDefault: true);

        var html = await GetAsync("/Account/Login");

        html.ShouldContain("data-design=\"minimal\"");
        html.ShouldContain("<h1>Hello</h1>");
    }

    [Fact]
    public async Task A_theme_naming_a_deleted_design_shows_the_default_design()
    {
        Options.Design = new SignInDesign { Layout = SignInLayouts.Split };
        await CreateThemeAsync("Gone", "gone", makeDefault: true);

        (await GetAsync("/Account/Login")).ShouldContain("data-design=\"split\"");
    }

    [Fact]
    public async Task The_theme_the_browser_used_last_picks_its_design_and_colors_once_the_web_app_names_it_in_the_authorization()
    {
        Options.Design = new SignInDesign
        {
            Layout = SignInLayouts.Card,
            Designs = [new NamedSignInDesign { Key = "frost", Name = "Frost", Layout = SignInLayouts.Spotlight }],
        };
        var theme = await CreateThemeAsync("Frost", "frost", makeDefault: false, primary: "#0a7d5a");
        var flow = new OidcFlow(app);

        using var authorize = await flow.Browser.GetAsync(flow.AuthorizeUrl + $"&{SignInDesign.ThemeParameter}={theme}", Ct);
        using var login = await flow.Browser.GetAsync("/Account/Login", Ct);
        var html = await login.Content.ReadAsStringAsync(Ct);

        authorize.Headers.GetValues("Set-Cookie").ShouldContain(c => c.StartsWith($"{AuthBrandingProvider.ThemeCookie}={theme}", StringComparison.Ordinal)
            && c.Contains("httponly", StringComparison.OrdinalIgnoreCase) && c.Contains("samesite=lax", StringComparison.OrdinalIgnoreCase));
        html.ShouldContain("data-design=\"spotlight\"");
        html.ShouldContain("--signal:#0a7d5a;");
        // other browsers keep the default theme and its design
        (await GetAsync("/Account/Login")).ShouldContain("data-design=\"card\"");
    }

    [Theory]
    [InlineData("not-a-guid")]
    [InlineData("00000000-0000-0000-0000-000000000001")]
    public async Task A_theme_cookie_of_no_theme_the_page_may_show_falls_back_to_the_default_theme(string cookie)
    {
        Options.Design = new SignInDesign { Layout = SignInLayouts.Split, Designs = [new NamedSignInDesign { Key = "frost", Layout = SignInLayouts.Stack }] };

        (await GetWithThemeCookieAsync(cookie)).ShouldContain("data-design=\"split\"");
    }

    [Fact]
    public async Task An_unpublished_theme_of_the_browser_does_not_count()
    {
        Options.Design = new SignInDesign { Layout = SignInLayouts.Split, Designs = [new NamedSignInDesign { Key = "frost", Layout = SignInLayouts.Stack }] };
        var theme = await CreateThemeAsync("Hidden", "frost", makeDefault: false, published: false);

        (await GetWithThemeCookieAsync(theme.ToString())).ShouldContain("data-design=\"split\"");
    }

    [Fact]
    public async Task A_published_theme_of_the_browser_shows_its_design_on_every_account_page()
    {
        Options.Design = new SignInDesign { Layout = SignInLayouts.Split, Designs = [new NamedSignInDesign { Key = "frost", Layout = SignInLayouts.Stack }] };
        var theme = await CreateThemeAsync("Shown", "frost", makeDefault: false);

        (await GetWithThemeCookieAsync(theme.ToString())).ShouldContain("data-design=\"stack\"");
        (await GetWithThemeCookieAsync(theme.ToString(), "/Account/ForgotPassword")).ShouldContain("data-design=\"stack\"");
    }

    [Fact]
    public async Task The_preview_of_a_named_design_shows_its_look()
    {
        Options.Design = new SignInDesign { Layout = SignInLayouts.Card };
        using var request = new HttpRequestMessage(HttpMethod.Get, SignInPreview.Path + "?design=" + Uri.EscapeDataString("""{"layout":"Poster"}"""));
        request.Headers.Add("Sec-Fetch-Dest", "iframe");

        using var response = await app.Browser().SendAsync(request, Ct);

        (await response.Content.ReadAsStringAsync(Ct)).ShouldContain("data-design=\"poster\"");
    }

    [Fact]
    public async Task An_unknown_layout_falls_back_to_the_default()
    {
        Options.Design = new SignInDesign { Layout = "Missing" };

        (await GetAsync("/Account/Login")).ShouldContain("data-design=\"slide\"");
    }

    [Fact]
    public void Layout_names_and_media_addresses_that_could_escape_are_dropped()
    {
        var design = AuthBrandingProvider.Checked(new SignInDesign { Layout = "../Secret", MediaUrl = "javascript:alert(1)" });
        AuthBrandingProvider.Checked(new SignInDesign { MediaUrl = "//evil.test/x.png" }).MediaUrl.ShouldBeNull();

        design.Layout.ShouldBeNull();
        design.MediaUrl.ShouldBeNull();
        AuthBrandingProvider.Checked(new SignInDesign { BackgroundUrl = "javascript:alert(1)" }).BackgroundUrl.ShouldBeNull();
        AuthBrandingProvider.Checked(new SignInDesign { BackgroundUrl = "/\\evil.test/x.png" }).BackgroundUrl.ShouldBeNull();
        AuthBrandingProvider.Checked(new SignInDesign { BackgroundUrl = "data:image/png;base64,AA" }).BackgroundUrl.ShouldBeNull();
        AuthBrandingProvider.Checked(new SignInDesign { BackgroundUrl = "/media/sky.jpg", BackgroundDim = -5 }).ShouldSatisfyAllConditions(
            d => d.BackgroundUrl.ShouldBe("/media/sky.jpg"), d => d.BackgroundDim.ShouldBe(0));
        new AuthBranding("App", null, null, new SignInDesign { BackgroundUrl = "/v/sky.MP4" }).BackgroundIsVideo.ShouldBeTrue();
        new AuthBranding("App", null, null, new SignInDesign { MediaUrl = "/v/intro.webm?x=1" }).MediaIsVideo.ShouldBeTrue();
    }

    [Theory]
    [InlineData("data:image/png;base64,iVBORw0KGgo=", "data:image/png;base64,iVBORw0KGgo=")]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"></svg>", "data:image/svg&#x2B;xml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciPjwvc3ZnPg==")]
    public async Task The_account_pages_show_the_logo_of_the_default_theme_as_data_url(string logo, string shown)
    {
        var palette = JsonSerializer.SerializeToElement(new { Primary = "#123456" });
        var created = await OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId, new CreateTheme(new ThemeRequest("Logo", palette, palette, null, null, logo, null)));
        (await OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId, new SetDefaultTheme(created.Value.Id))).IsSuccess.ShouldBeTrue();
        await ForgetBrandingAsync();

        (await GetAsync("/Account/Login")).ShouldContain($"<img src=\"{shown}\"");
    }

    [Fact]
    public async Task The_preview_shows_registration_and_forgot_password_with_the_unsaved_design()
    {
        // closed, as by default: the preview shows the account step all the same
        var register = await PreviewAsync(SignInPreview.RegisterPath, """{"layout":"Card","accent":"#002c61"}""");
        register.ShouldContain("id=\"email\"");
        register.ShouldContain("data-step=\"account\"");
        register.ShouldContain("--signal:#002c61");
        (await app.Browser().GetAsync("/Account/Register", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        var forgot = await PreviewAsync(SignInPreview.ForgotPasswordPath, """{"layout":"Split"}""");
        forgot.ShouldContain("class=\"split");
        forgot.ShouldContain("name=\"Input.Email\"");
    }

    [Fact]
    public async Task The_external_only_preview_hides_the_password_and_shows_the_providers()
    {
        var html = await PreviewAsync(SignInPreview.Path + "?state=external&x=1", """{"layout":"Card"}""");

        html.ShouldNotContain("data-sign-in=\"password\"");
        html.ShouldContain("data-provider=\"keycloak\"");
        html.ShouldNotContain("data-provider=\"google\"");
    }

    [Fact]
    public async Task Without_providers_the_external_only_preview_shows_two_samples()
    {
        await app.SetSettingAsync(AuthSettings.SignInMethods, "password");
        await app.App.Services.GetRequiredService<HybridCache>().RemoveByTagAsync("coworkee:settings", Ct);

        var html = await PreviewAsync(SignInPreview.Path + "?state=external&x=1", """{"layout":"Card"}""");

        html.ShouldNotContain("data-sign-in=\"password\"");
        html.ShouldContain("data-provider=\"google\"");
        html.ShouldContain("data-provider=\"microsoft\"");
        html.ShouldNotContain("data-provider=\"keycloak\"");
    }

    [Theory]
    [InlineData("dark", "dark")]
    [InlineData("light", "light")]
    [InlineData("%3Cx%3E", "system")]
    public async Task The_preview_follows_the_chosen_mode(string mode, string shown)
    {
        (await PreviewAsync(SignInPreview.Path + "?mode=" + mode + "&x=1", """{"layout":"Card"}""")).ShouldContain($"data-mode=\"{shown}\"");
        // outside the preview the parameter means nothing
        (await GetAsync("/Account/Login?mode=dark")).ShouldContain("data-mode=\"system\"");
    }

    private async Task<string> PreviewAsync(string path, string design)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path + (path.Contains('?') ? "&" : "?") + "design=" + Uri.EscapeDataString(design));
        request.Headers.Add("Sec-Fetch-Dest", "iframe");
        using var response = await app.Browser().SendAsync(request, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await response.Content.ReadAsStringAsync(Ct);
    }

    private async Task<Guid> CreateThemeAsync(string name, string design, bool makeDefault, string primary = "#123456", bool published = true)
    {
        var palette = JsonSerializer.SerializeToElement(new { Primary = primary });
        var options = JsonSerializer.SerializeToElement(new Dictionary<string, string> { [SignInDesign.ThemeOption] = design });
        var created = await OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId,
            new CreateTheme(new ThemeRequest(name, palette, palette, null, null, null, null, Options: options, IsPublished: published)));
        created.IsSuccess.ShouldBeTrue();
        if (makeDefault)
        {
            (await OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId, new SetDefaultTheme(created.Value.Id))).IsSuccess.ShouldBeTrue();
        }

        await ForgetBrandingAsync();
        return created.Value.Id;
    }

    private async Task<string> GetWithThemeCookieAsync(string theme, string path = "/Account/Login")
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("Cookie", $"{AuthBrandingProvider.ThemeCookie}={theme}");
        using var response = await app.Browser().SendAsync(request, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await response.Content.ReadAsStringAsync(Ct);
    }

    // a theme that still carries the former per theme design: it no longer counts
    private async Task UseThemeAsync()
    {
        var palette = JsonSerializer.SerializeToElement(new { Primary = "#123456" });
        var created = await OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId, new CreateTheme(new ThemeRequest("Brand", palette, palette, null, null, null, null,
            Options: JsonSerializer.SerializeToElement(new { SignIn = new { Layout = "Split" } }))));
        (await OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId, new SetDefaultTheme(created.Value.Id))).IsSuccess.ShouldBeTrue();
        await ForgetBrandingAsync();
    }

    private async Task<string> GetAsync(string path)
    {
        using var response = await app.Browser().GetAsync(path, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await response.Content.ReadAsStringAsync(Ct);
    }

    private ValueTask ForgetBrandingAsync() => app.App.Services.GetRequiredService<HybridCache>().RemoveAsync("coworkee:auth-branding", Ct);
}
