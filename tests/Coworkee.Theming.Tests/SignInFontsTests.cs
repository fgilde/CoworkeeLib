using Coworkee.Contracts.Theming;

namespace Coworkee.Theming.Tests;

public sealed class SignInFontsTests
{
    [Fact]
    public void Every_family_has_its_files_and_licence()
    {
        var licences = Path.Combine(Root(), "src", "Coworkee.Theming", "Fonts", "LICENSES");
        foreach (var family in SignInFontFamilies.All)
        {
            var files = SignInFonts.Files(family);
            files.Count.ShouldBeGreaterThanOrEqualTo(2, family);
            foreach (var file in files)
            {
                using var stream = SignInFonts.Open(file.FileName);
                stream.ShouldNotBeNull(file.FileName);
                var signature = new byte[4];
                stream.ReadExactly(signature);
                System.Text.Encoding.ASCII.GetString(signature).ShouldBe("wOF2", file.FileName);
            }

            var licence = Path.Combine(licences, family.ToLowerInvariant().Replace(' ', '-') + ".txt");
            File.Exists(licence).ShouldBeTrue(licence);
            File.ReadAllText(licence).ShouldContain("SIL Open Font License");
        }

        SignInFonts.Files("montserrat").ShouldNotBeEmpty();
        SignInFonts.Files("Comic Sans").ShouldBeEmpty();
    }

    [Fact]
    public void Face_css_points_at_the_prefix_with_ranges_and_swap()
    {
        var css = SignInFonts.FaceCss("Montserrat", "/auth-assets/fonts/");

        css.ShouldContain("font-family:\"Montserrat\"");
        css.ShouldContain("url(\"/auth-assets/fonts/montserrat-latin-");
        css.ShouldContain("unicode-range:U+0000-00FF");
        css.ShouldContain("font-display:swap");
        css.ShouldContain("font-weight:100 900");
        SignInFonts.FaceCss("Lato", "../fonts/").ShouldContain("font-weight:700");
    }

    [Theory]
    [InlineData("../auth.css")]
    [InlineData("x.ttf")]
    [InlineData("Montserrat-latin-variable.woff2")]
    [InlineData("nope.woff2")]
    public void Unknown_names_open_nothing(string name) => SignInFonts.Open(name).ShouldBeNull();

    [Theory]
    [InlineData("https://files.test/brand.ttf", "truetype")]
    [InlineData("/fonts/brand.woff2", "woff2")]
    [InlineData("/fonts/brand.WOFF", "woff")]
    [InlineData("/fonts/brand.otf?v=2", "opentype")]
    public void A_custom_font_gets_its_format_from_the_extension(string url, string format)
    {
        var css = SignInFonts.CustomFaceCss(url);

        css.ShouldContain($"font-family:\"{SignInFonts.CustomFamily}\"");
        css.ShouldContain($"url(\"{url}\") format(\"{format}\")");
    }

    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Coworkee.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("repository root not found");
    }
}
