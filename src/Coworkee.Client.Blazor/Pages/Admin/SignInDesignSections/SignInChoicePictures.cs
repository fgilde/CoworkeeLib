using Coworkee.Contracts.Theming;

namespace Coworkee.Client.Blazor.Pages.Admin.SignInDesignSections;

/// <summary>The small pictures of <see cref="SignInChoiceTiles{T}"/>: inline SVG in the colours of the current theme, so they read in light and dark mode.</summary>
internal static class SignInChoicePictures
{
    private const string Line = "fill:var(--mud-palette-text-secondary)";
    private const string Box = "fill:none;stroke:var(--mud-palette-text-secondary);stroke-width:1.5";
    private const string Accent = "fill:var(--mud-palette-primary)";
    private const string Card = "fill:var(--mud-palette-surface);stroke:var(--mud-palette-lines-default)";
    private const string Page = "fill:var(--mud-palette-background-gray)";

    public static string For<T>(T value) where T : struct, Enum => Svg((object)value switch
    {
        SignInFieldStyle.Stacked => Rect(8, 8, 22, 3, Line) + Rect(8, 14, 48, 13, Box, 3),
        SignInFieldStyle.Floating => Rect(8, 10, 48, 19, Box, 3) + Rect(12, 13, 14, 2.5, Line) + Rect(12, 20, 26, 3, Line),
        SignInFieldStyle.Inline => Rect(6, 18, 14, 3, Line) + Rect(24, 12, 34, 15, "fill:var(--mud-palette-action-default-hover);stroke:none", 3),
        SignInCorners.Round => Rect(12, 7, 40, 26, Box, 9),
        SignInCorners.Soft => Rect(12, 7, 40, 26, Box, 3),
        SignInCorners.Square => Rect(12, 7, 40, 26, Box),
        SignInLogoPlacement.Card => Rect(0, 0, 64, 40, Page) + Rect(20, 6, 24, 30, Card, 2) + Circle(32, 12, 3, Accent) + Rect(25, 19, 14, 2.5, Line) + Rect(25, 25, 14, 2.5, Line),
        SignInLogoPlacement.PageTopLeft => Rect(0, 0, 64, 40, Page) + Circle(7, 7, 3, Accent) + Rect(22, 8, 24, 26, Card, 2) + Rect(27, 15, 14, 2.5, Line) + Rect(27, 21, 14, 2.5, Line),
        SignInLanguageSwitch.Hidden => Rect(14, 8, 36, 24, Card, 2) + Rect(20, 14, 24, 2.5, Line) + Rect(20, 21, 24, 2.5, Line),
        SignInLanguageSwitch.Globe => Circle(32, 20, 11, Box) + Ellipse(32, 20, 5, 11, Box) + Rect(21, 19.25, 22, 1.5, Line),
        SignInLanguageSwitch.List => Rect(8, 18, 12, 4, Line, 1) + Rect(26, 18, 12, 4, Accent, 1) + Rect(44, 18, 12, 4, Line, 1),
        SignInProviderPlacement.Above => Rect(14, 5, 36, 6, Accent, 3) + Rect(14, 13, 36, 6, Accent, 3) + Rect(14, 24, 36, 4, Box, 1) + Rect(14, 31, 36, 4, Box, 1),
        SignInProviderPlacement.Below => Rect(14, 5, 36, 4, Box, 1) + Rect(14, 12, 36, 4, Box, 1) + Rect(14, 21, 36, 6, Accent, 3) + Rect(14, 29, 36, 6, Accent, 3),
        _ => string.Empty,
    });

    private static string Svg(string body) =>
        $"<svg viewBox=\"0 0 64 40\" width=\"64\" height=\"40\" focusable=\"false\" xmlns=\"http://www.w3.org/2000/svg\">{body}</svg>";

    private static string Rect(double x, double y, double width, double height, string style, double radius = 0) =>
        FormattableString.Invariant($"<rect x=\"{x}\" y=\"{y}\" width=\"{width}\" height=\"{height}\" rx=\"{radius}\" style=\"{style}\"/>");

    private static string Circle(double x, double y, double radius, string style) =>
        FormattableString.Invariant($"<circle cx=\"{x}\" cy=\"{y}\" r=\"{radius}\" style=\"{style}\"/>");

    private static string Ellipse(double x, double y, double rx, double ry, string style) =>
        FormattableString.Invariant($"<ellipse cx=\"{x}\" cy=\"{y}\" rx=\"{rx}\" ry=\"{ry}\" style=\"{style}\"/>");
}
