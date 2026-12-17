using System.Text.Json;
using Coworkee.Contracts.Theming;
using Microsoft.Extensions.Configuration;

namespace Coworkee.Theming.Tests;

public sealed class SignInDesignTests
{
    private static SignInDesign Design() => new()
    {
        Layout = SignInLayouts.Split,
        MediaUrl = "/media/hero.jpg",
        ShowAppName = false,
        LoadingScreen = LoadingScreenBackground.Plain,
        Texts = new SignInTexts { Title = "Welcome" },
        Designs = [new NamedSignInDesign { Key = "night", Name = "Night", Layout = SignInLayouts.Stack, BackgroundUrl = "/media/sky.jpg", BackgroundDim = 30, Tilt = 9, CardWidth = 520,
            PanelFill = new SignInFill { Color = "primary" } }],
    };

    [Fact]
    public void The_card_width_is_stored_with_the_design_and_left_out_when_empty()
    {
        var json = JsonSerializer.Serialize(new SignInDesign { Designs = [new NamedSignInDesign { Key = "wide", CardWidth = 520 }] }, JsonSerializerOptions.Web);

        json.ShouldContain("\"cardWidth\":520");
        var read = JsonSerializer.Deserialize<SignInDesign>(json, JsonSerializerOptions.Web)!;
        read.Designs.Single().CardWidth.ShouldBe(520);
        read.CardWidth.ShouldBeNull();
        var copy = new NamedSignInDesign();
        copy.CopyLook(read.Designs.Single());
        copy.CardWidth.ShouldBe(520);
        JsonSerializer.Deserialize<SignInDesign>("""{"layout":"Card"}""", JsonSerializerOptions.Web)!.CardWidth.ShouldBeNull();
    }

    [Fact]
    public void A_theme_naming_a_design_gets_its_look_with_the_texts_and_app_name_of_the_default_design()
    {
        var shown = Design().For("NIGHT");

        shown.Layout.ShouldBe(SignInLayouts.Stack);
        shown.Tilt.ShouldBe(9);
        shown.CardWidth.ShouldBe(520);
        shown.PanelFill!.Color.ShouldBe("primary");
        shown.PanelFill.ShouldNotBeSameAs(Design().Designs[0].PanelFill);
        shown.MediaUrl.ShouldBeNull();
        shown.BackgroundUrl.ShouldBe("/media/sky.jpg");
        shown.BackgroundDim.ShouldBe(30);
        shown.ShowAppName.ShouldBeFalse();
        shown.LoadingScreen.ShouldBe(LoadingScreenBackground.Plain);
        shown.Texts.Title.ShouldBe("Welcome");
        shown.Designs.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("gone")]
    public void Without_a_design_or_with_one_that_is_gone_the_default_design_shows(string? key)
    {
        var design = Design();

        design.For(key).ShouldBeSameAs(design);
    }

    [Fact]
    public void The_key_comes_from_the_theme_options()
    {
        SignInDesign.KeyOf(JsonSerializer.SerializeToElement(new Dictionary<string, object> { [SignInDesign.ThemeOption] = "night", ["Dense"] = true })).ShouldBe("night");
        SignInDesign.KeyOf(JsonSerializer.SerializeToElement(new Dictionary<string, object> { [SignInDesign.ThemeOption] = "" })).ShouldBeNull();
        SignInDesign.KeyOf(JsonSerializer.SerializeToElement(new Dictionary<string, object> { [SignInDesign.ThemeOption] = 3 })).ShouldBeNull();
        SignInDesign.KeyOf(JsonSerializer.SerializeToElement(new { SignIn = new { Layout = "Split" } })).ShouldBeNull(); // the former per theme design
        SignInDesign.KeyOf(null).ShouldBeNull();
    }

    [Fact]
    public void A_stored_design_from_before_the_named_designs_reads_as_before()
    {
        var design = JsonSerializer.Deserialize<SignInDesign>("""{"layout":"Split","mediaUrl":"/media/welcome.jpg","mediaSide":"Right","texts":{"title":"Hi"}}""", JsonSerializerOptions.Web)!;

        design.Designs.ShouldBeEmpty();
        design.For(null).ShouldBeSameAs(design);
        design.Layout.ShouldBe(SignInLayouts.Split);
        design.MediaSide.ShouldBe(SignInMediaSide.Right);
        design.Texts.Title.ShouldBe("Hi");
    }

    [Fact]
    public void The_configuration_binds_the_named_designs()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Design:Layout"] = "Card",
            ["Design:Designs:0:Key"] = "glass",
            ["Design:Designs:0:Name"] = "Frosted",
            ["Design:Designs:0:Layout"] = "Glass",
            ["Design:Designs:0:MediaUrl"] = "/media/sea.mp4",
        }).Build();

        var design = configuration.GetSection("Design").Get<SignInDesign>()!;

        design.Layout.ShouldBe(SignInLayouts.Card);
        design.Find("glass").ShouldNotBeNull().ShouldSatisfyAllConditions(d => d.Name.ShouldBe("Frosted"), d => d.MediaUrl.ShouldBe("/media/sea.mp4"));
        // read as stored; the pages and the editor turn it into the card it became (Normalize)
        design.For("glass").Layout.ShouldBe("Glass");
    }

    [Fact]
    public void Split_slide_and_poster_have_a_media_panel_beside_the_form()
    {
        SignInLayouts.All.Where(SignInLayouts.HasPanel).ShouldBe([SignInLayouts.Split, SignInLayouts.Slide, SignInLayouts.Poster]);
        SignInLayouts.HasPanel(null).ShouldBeTrue(); // the default, slide
    }

    [Fact]
    public void There_are_seven_layouts_and_glass_and_aurora_are_no_longer_among_them()
    {
        SignInLayouts.All.ShouldBe(["Card", "Split", "Slide", "Spotlight", "Poster", "Stack", "Minimal"]);
        SignInLayouts.Default.ShouldBe(SignInLayouts.Slide);
        SignInLayouts.IsFormer("glass").ShouldBeTrue();
        SignInLayouts.IsFormer("Aurora").ShouldBeTrue();
        SignInLayouts.IsFormer("Card").ShouldBeFalse();
        SignInLayouts.IsFormer(null).ShouldBeFalse();
    }

    [Theory]
    [InlineData("Glass", null, SignInSurface.Glass, null, "/media/sea.mp4")]
    [InlineData("glass", "/media/sky.jpg", SignInSurface.Glass, null, "/media/sky.jpg")]
    [InlineData("Aurora", null, null, SignInAnimation.Aurora, null)]
    public void Stored_glass_and_aurora_designs_become_the_card_with_surface_and_animation(string layout, string? background, SignInSurface? surface, SignInAnimation? animation, string? expectedBackground)
    {
        var design = new SignInDesign { Layout = layout, MediaUrl = "/media/sea.mp4", BackgroundUrl = background, Designs = [new NamedSignInDesign { Key = "n", Layout = layout }] };

        design.Normalize();

        design.Layout.ShouldBe(SignInLayouts.Card);
        design.Surface.ShouldBe(surface);
        design.Animation.ShouldBe(animation);
        design.BackgroundUrl.ShouldBe(expectedBackground);
        design.MediaUrl.ShouldBe("/media/sea.mp4"); // the loading screen may still show it
        design.Designs[0].Layout.ShouldBe(SignInLayouts.Card);
    }

    [Fact]
    public void Normalizing_keeps_other_layouts_and_own_settings_and_can_keep_the_former_name()
    {
        var split = new SignInDesign { Layout = SignInLayouts.Split };
        split.Normalize();
        var solid = new SignInDesign { Layout = "Glass", Surface = SignInSurface.Solid };
        solid.Normalize();
        var kept = new SignInDesign { Layout = "Aurora" };
        kept.Normalize(keepLayout: true);

        split.Layout.ShouldBe(SignInLayouts.Split);
        split.Surface.ShouldBeNull();
        solid.Surface.ShouldBe(SignInSurface.Solid);
        kept.Layout.ShouldBe("Aurora");
        kept.Animation.ShouldBe(SignInAnimation.Aurora);
    }

    [Fact]
    public void Copying_a_look_copies_every_option_and_the_fills_as_copies()
    {
        var from = new NamedSignInDesign
        {
            Layout = SignInLayouts.Minimal, Surface = SignInSurface.Glass, Animation = SignInAnimation.Aurora, Tilt = 4, LogoSize = SignInLogoSize.Large,
            PageFill = new SignInFill { Gradient = new SignInGradient { Kind = SignInGradientKind.Conic, Angle = 40, Animated = true, Stops = [new() { Color = "#000", Position = 0 }, new() { Color = "#fff", Position = 100 }] } },
            PanelFill = new SignInFill { Color = "secondary" },
        };
        var to = new NamedSignInDesign();

        to.CopyLook(from);
        to.PageFill!.Gradient!.Stops[0].Color = "#123";

        to.ShouldSatisfyAllConditions(
            t => t.Layout.ShouldBe(SignInLayouts.Minimal), t => t.Surface.ShouldBe(SignInSurface.Glass), t => t.Animation.ShouldBe(SignInAnimation.Aurora),
            t => t.Tilt.ShouldBe(4), t => t.LogoSize.ShouldBe(SignInLogoSize.Large), t => t.PanelFill!.Color.ShouldBe("secondary"),
            t => t.PageFill!.Gradient!.Kind.ShouldBe(SignInGradientKind.Conic), t => t.PageFill!.Gradient!.Animated.ShouldBeTrue());
        from.PageFill.Gradient.Stops[0].Color.ShouldBe("#000");
    }

    [Fact]
    public void The_new_options_round_trip_through_json_and_the_configuration()
    {
        var json = """{"layout":"Stack","surface":"Glass","animation":"Aurora","tilt":8,"logoSize":"Small","pageFill":{"color":"#101010"},"panelFill":{"gradient":{"kind":"Radial","angle":0,"stops":[{"color":"primary","position":0},{"color":"#fff","position":100}],"animated":true}}}""";
        var design = JsonSerializer.Deserialize<SignInDesign>(json, JsonSerializerOptions.Web)!;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Design:Layout"] = "Stack",
            ["Design:Surface"] = "Glass",
            ["Design:PanelFill:Gradient:Kind"] = "Conic",
            ["Design:PanelFill:Gradient:Stops:0:Color"] = "#000",
            ["Design:PanelFill:Gradient:Stops:1:Color"] = "#fff",
            ["Design:PanelFill:Gradient:Stops:1:Position"] = "100",
        }).Build().GetSection("Design").Get<SignInDesign>()!;

        design.Surface.ShouldBe(SignInSurface.Glass);
        design.LogoSize.ShouldBe(SignInLogoSize.Small);
        design.PanelFill!.Gradient!.Kind.ShouldBe(SignInGradientKind.Radial);
        JsonSerializer.Serialize(design, JsonSerializerOptions.Web).ShouldContain("\"surface\":\"Glass\"");
        configuration.Surface.ShouldBe(SignInSurface.Glass);
        configuration.PanelFill!.Gradient!.Kind.ShouldBe(SignInGradientKind.Conic);
        configuration.PanelFill.Gradient.Stops.Select(s => s.Position).ShouldBe([0, 100]);
    }

    private static NamedSignInDesign EveryNewBlock() => new()
    {
        Key = "realtime",
        Name = "Realtime",
        Layout = SignInLayouts.Card,
        BackgroundVideoUrl = "/sign-in/bg.mp4",
        FieldStyle = SignInFieldStyle.Inline,
        Font = "Montserrat",
        FontUrl = "/sign-in/brand.woff2",
        Corners = SignInCorners.Square,
        LogoUrl = "/sign-in/logo.svg",
        CardLogoUrl = "/sign-in/word.svg",
        CardLogoDarkUrl = "/sign-in/word-dark.svg",
        LogoPlacement = SignInLogoPlacement.PageTopLeft,
        Accent = "#002c61",
        LanguageSwitch = SignInLanguageSwitch.Globe,
        ProviderPlacement = SignInProviderPlacement.Below,
    };

    [Fact]
    public void Copy_look_copies_every_new_block()
    {
        var shown = new SignInDesign().With(EveryNewBlock());

        shown.BackgroundVideoUrl.ShouldBe("/sign-in/bg.mp4");
        shown.FieldStyle.ShouldBe(SignInFieldStyle.Inline);
        shown.Font.ShouldBe("Montserrat");
        shown.FontUrl.ShouldBe("/sign-in/brand.woff2");
        shown.Corners.ShouldBe(SignInCorners.Square);
        shown.LogoUrl.ShouldBe("/sign-in/logo.svg");
        shown.CardLogoUrl.ShouldBe("/sign-in/word.svg");
        shown.CardLogoDarkUrl.ShouldBe("/sign-in/word-dark.svg");
        shown.LogoPlacement.ShouldBe(SignInLogoPlacement.PageTopLeft);
        shown.Accent.ShouldBe("#002c61");
        shown.LanguageSwitch.ShouldBe(SignInLanguageSwitch.Globe);
        shown.ProviderPlacement.ShouldBe(SignInProviderPlacement.Below);
    }

    [Fact]
    public void New_designs_leave_every_new_block_empty()
    {
        foreach (SignInLook look in new SignInLook[] { new SignInDesign(), new NamedSignInDesign() })
        {
            look.BackgroundVideoUrl.ShouldBeNull();
            look.FieldStyle.ShouldBeNull();
            look.Font.ShouldBeNull();
            look.FontUrl.ShouldBeNull();
            look.Corners.ShouldBeNull();
            look.LogoUrl.ShouldBeNull();
            look.CardLogoUrl.ShouldBeNull();
            look.CardLogoDarkUrl.ShouldBeNull();
            look.LogoPlacement.ShouldBeNull();
            look.Accent.ShouldBeNull();
            look.LanguageSwitch.ShouldBeNull();
            look.ProviderPlacement.ShouldBeNull();
        }

        new SignInDesign().ActiveDesign.ShouldBeNull();
    }

    [Fact]
    public void For_takes_the_themes_pick_then_the_active_design_then_the_default()
    {
        var design = new SignInDesign
        {
            Layout = SignInLayouts.Slide,
            Texts = new SignInTexts { Title = "Welcome" },
            Designs =
            [
                new NamedSignInDesign { Key = "a", Name = "A", Layout = SignInLayouts.Split },
                new NamedSignInDesign { Key = "b", Name = "B", Layout = SignInLayouts.Stack },
            ],
            ActiveDesign = "b",
        };

        design.Active!.Key.ShouldBe("b");
        design.For("a").Layout.ShouldBe(SignInLayouts.Split);
        design.For(null).Layout.ShouldBe(SignInLayouts.Stack);
        design.For("gone").Layout.ShouldBe(SignInLayouts.Stack);
        design.For("a").Texts.Title.ShouldBe("Welcome");
        design.For(null).Texts.Title.ShouldBe("Welcome");
    }

    [Fact]
    public void For_falls_back_when_the_active_design_is_gone()
    {
        var design = Design();
        design.ActiveDesign = "x";

        design.Active.ShouldBeNull();
        design.For(null).ShouldBeSameAs(design);
    }

    [Fact]
    public void Blocks_follow_the_layout_or_the_template()
    {
        var card = SignInBlockSets.For("Card", []);
        card.HasFlag(SignInBlocks.Surface).ShouldBeTrue();
        card.HasFlag(SignInBlocks.CardLogo).ShouldBeTrue();
        card.HasFlag(SignInBlocks.Panel).ShouldBeFalse();

        var split = SignInBlockSets.For("Split", []);
        split.HasFlag(SignInBlocks.Panel).ShouldBeTrue();
        split.HasFlag(SignInBlocks.Surface).ShouldBeFalse();

        SignInBlockSets.For("Stack", []).HasFlag(SignInBlocks.Tilt).ShouldBeTrue();
        SignInBlockSets.For("Minimal", []).HasFlag(SignInBlocks.LogoSize).ShouldBeTrue();
        SignInBlockSets.For("frame", [new SignInTemplateDto("Frame", "Frame", null, null, "Card", SignInBlocks.Font)]).ShouldBe(SignInBlocks.Font);
    }

    [Fact]
    public void Accent_takes_six_digit_hex_only_and_picks_its_text_color()
    {
        SignInAccent.IsValid("#002c61").ShouldBeTrue();
        SignInAccent.ContrastText("#002c61").ShouldBe("#ffffff");
        SignInAccent.ContrastText("#ffe600").ShouldBe("#000000");
        SignInAccent.IsValid("red").ShouldBeFalse();
        SignInAccent.IsValid("#fff").ShouldBeFalse();
        SignInAccent.IsValid("#002c61;").ShouldBeFalse();
        SignInAccent.IsValid(null).ShouldBeFalse();
    }

    [Theory]
    [InlineData("#002c61")]
    [InlineData("#000000")]
    [InlineData("#7c4dff")]
    [InlineData("#d0471e")]
    public void Accent_text_on_a_dark_card_reaches_4_5_to_1_with_the_least_white(string accent)
    {
        var readable = SignInAccent.ReadableOnDark(accent);

        Contrast(readable, SignInAccent.DarkCard).ShouldBeGreaterThanOrEqualTo(4.5);
        SignInAccent.IsValid(readable).ShouldBeTrue();
        // each of these is too dark there itself
        readable.ShouldNotBe(accent);
    }

    [Fact]
    public void A_light_accent_stays_as_it_is_on_a_dark_card() => SignInAccent.ReadableOnDark("#ffe600").ShouldBe("#ffe600");

    private static double Contrast(string a, string b)
    {
        static double L(string c) => new[] { 1, 3, 5 }.Select(i => int.Parse(c.AsSpan(i, 2), System.Globalization.NumberStyles.HexNumber) / 255d)
            .Select(v => v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4)).Zip([0.2126, 0.7152, 0.0722], (v, w) => v * w).Sum();
        var (x, y) = (L(a), L(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    [Fact]
    public void Font_names_are_the_bundled_ones()
    {
        SignInFontFamilies.All.Count.ShouldBe(8);
        SignInFontFamilies.IsKnown("montserrat").ShouldBeTrue();
        SignInFontFamilies.Canonical("montserrat").ShouldBe("Montserrat");
        SignInFontFamilies.IsKnown("../x").ShouldBeFalse();
        SignInFontFamilies.Canonical("../x").ShouldBeNull();
    }

    [Fact]
    public void A_design_round_trips_as_json_with_names_for_the_enums()
    {
        var design = new SignInDesign { Designs = [EveryNewBlock()], ActiveDesign = "realtime", FieldStyle = SignInFieldStyle.Inline };

        var json = JsonSerializer.Serialize(design, JsonSerializerOptions.Web);

        json.ShouldContain("\"fieldStyle\":\"Inline\"");
        json.ShouldContain("\"languageSwitch\":\"Globe\"");
        json.ShouldContain("\"activeDesign\":\"realtime\"");
        var back = JsonSerializer.Deserialize<SignInDesign>(json, JsonSerializerOptions.Web)!;
        back.FieldStyle.ShouldBe(SignInFieldStyle.Inline);
        back.ActiveDesign.ShouldBe("realtime");
        JsonSerializer.Serialize(back.Designs[0], JsonSerializerOptions.Web).ShouldBe(JsonSerializer.Serialize(design.Designs[0], JsonSerializerOptions.Web));
    }
}
