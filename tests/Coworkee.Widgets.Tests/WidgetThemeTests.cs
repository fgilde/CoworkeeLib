using Bunit;
using Coworkee.Widgets.Testing;
using MudBlazor;
using MudBlazor.Utilities;

namespace Coworkee.Widgets.Tests;

public sealed class WidgetThemeTests
{
    private static readonly Action<WidgetRegistry> Widgets = w => w.UseJson(AppJson.Default);

    [Fact]
    public void Typography_is_px_and_palette_comes_from_the_dto()
    {
        var theme = WidgetTheme.ToMudTheme(StubHandler.Theme("""{"Primary":"#123456","Secondary":"not a color"}""",
            """{"H1":{"FontSize":"3rem"}}""", """{"DefaultBorderRadius":"6px"}"""));

        theme.Typography.H1.FontSize.ShouldBe("48px");
        theme.Typography.Body1.FontSize.ShouldEndWith("px");
        theme.PaletteLight.Primary.ShouldBe(new MudColor("#123456"));
        theme.PaletteLight.Secondary.ShouldBe(new PaletteLight().Secondary);
        theme.LayoutProperties.DefaultBorderRadius.ShouldBe("6px");
        WidgetTheme.ToMudTheme(null).Typography.H1.FontSize.ShouldEndWith("px");
    }

    [Fact]
    public async Task Customer_variables_override_the_theme()
    {
        await using var ctx = new WidgetTestContext(Widgets)
        {
            Api = StubHandler.Boot(StubHandler.Theme("""{"Primary":"#123456"}""", """{"Default":{"FontFamily":["Inter","sans-serif"]}}""",
                """{"DefaultBorderRadius":"6px"}"""), [], out _),
        };

        var overlay = ctx.Render<CwOverlay>();

        overlay.WaitForAssertion(() =>
        {
            var style = overlay.Find("style").TextContent;
            style.ShouldStartWith(".cw-root{");
            style.ShouldContain("--mud-palette-primary:var(--cw-primary, " + new MudColor("#123456") + ")");
            style.ShouldContain("--mud-default-borderradius:var(--cw-radius, 6px)");
            style.ShouldContain("--mud-typography-default-family:var(--cw-font, Inter, sans-serif)");
            style.ShouldContain("--mud-typography-h1-family:var(--cw-font, Inter, sans-serif)");
        });
        // the variables are the ones MudBlazor's theme provider writes, with the same values
        var mud = string.Join('\n', overlay.FindAll("style").Skip(1).Select(s => s.TextContent));
        foreach (var variable in new[] { "--mud-palette-primary: " + new MudColor("#123456"), "--mud-default-borderradius: 6px",
                     "--mud-typography-default-family: Inter, sans-serif", "--mud-typography-overline-family: Inter, sans-serif" })
            mud.ShouldContain(variable);
    }
}
