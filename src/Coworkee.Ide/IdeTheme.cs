using System.Globalization;
using MudBlazor;
using MudBlazor.Utilities;

namespace Coworkee.Ide;

/// <summary>The IDE's colours (#rrggbb) and editor font; what the IDE did not send keeps MudBlazor's defaults.</summary>
public sealed record IdeTheme(bool Dark, string? Accent = null, string? Background = null, string? Foreground = null, string? Font = null, double? FontSize = null)
{
    /// <summary>The base size when the IDE sends none: compact, as the IDEs' own tool windows.</summary>
    private const double DefaultPixels = 13;

    /// <summary>This theme with every field <paramref name="change"/> sets; <see cref="Dark"/> always from <paramref name="change"/>.</summary>
    public IdeTheme With(IdeTheme? change) => change is null
        ? this
        : new(change.Dark, change.Accent ?? Accent, change.Background ?? Background, change.Foreground ?? Foreground, change.Font ?? Font, change.FontSize ?? FontSize);

    public MudTheme ToMudTheme()
    {
        var theme = new MudTheme { LayoutProperties = new LayoutProperties { DefaultBorderRadius = "3px", DrawerWidthLeft = "190px", DrawerMiniWidthLeft = "44px" } };
        Palette palette = Dark ? theme.PaletteDark : theme.PaletteLight;
        if (Accent is not null && MudColor.TryParse(Accent, out var accent))
        {
            palette.Primary = accent;
            palette.Secondary = accent;
            palette.PrimaryContrastText = Contrast(accent);
            palette.SecondaryContrastText = Contrast(accent);
        }

        if (Background is not null && MudColor.TryParse(Background, out var background))
        {
            palette.Background = background;
            palette.Surface = background;
            palette.AppbarBackground = background;
            palette.DrawerBackground = background;
            palette.BackgroundGray = Shift(background, 0.04);
        }

        if (Foreground is not null && MudColor.TryParse(Foreground, out var foreground))
        {
            palette.TextPrimary = foreground;
            palette.AppbarText = foreground;
            palette.DrawerText = foreground;
            palette.DrawerIcon = foreground.SetAlpha(0.8);
            palette.ActionDefault = foreground.SetAlpha(0.8);
            palette.TextSecondary = foreground.SetAlpha(0.7);
            palette.TextDisabled = foreground.SetAlpha(0.4);
            palette.ActionDisabled = foreground.SetAlpha(0.3);
            palette.LinesDefault = foreground.SetAlpha(0.15);
            palette.LinesInputs = foreground.SetAlpha(0.3);
            palette.TableLines = foreground.SetAlpha(0.12);
            palette.Divider = foreground.SetAlpha(0.15);
            palette.HoverOpacity = 0.08;
        }

        // the IDE gives points; 1pt = 4/3 px
        var pixels = FontSize is { } size ? size * 4 / 3 : DefaultPixels;
        string[] family = Font is null ? ["Segoe UI", "system-ui", "sans-serif"] : [Font, "Segoe UI", "sans-serif"];
        var typography = theme.Typography;
        foreach (var (text, scale, weight) in new (BaseTypography Text, double Scale, string? Weight)[]
        {
            (typography.Default, 1, null), (typography.Body1, 1, null), (typography.Body2, 0.95, null), (typography.Button, 0.93, "500"),
            (typography.Caption, 0.85, null), (typography.Overline, 0.8, null), (typography.Subtitle1, 1.05, "600"), (typography.Subtitle2, 1, "600"),
            (typography.H6, 1.3, "600"), (typography.H5, 1.5, "600"), (typography.H4, 1.75, "600"), (typography.H3, 2, "600"), (typography.H2, 2.4, "600"), (typography.H1, 2.8, "600"),
        })
        {
            text.FontFamily = family;
            text.FontSize = Px(pixels * scale);
            text.LineHeight = "1.4";
            text.LetterSpacing = "normal";
            if (weight is not null)
            {
                text.FontWeight = weight;
            }
        }

        typography.Button.TextTransform = "none";
        typography.Overline.TextTransform = "uppercase";
        return theme;
    }

    private static string Px(double pixels) => pixels.ToString("0.##", CultureInfo.InvariantCulture) + "px";

    private static MudColor Contrast(MudColor color) => (0.299 * color.R) + (0.587 * color.G) + (0.114 * color.B) > 150 ? new MudColor("#000000") : new MudColor("#ffffff");

    /// <summary>A shade a little away from <paramref name="color"/>: lighter on dark backgrounds, darker on light ones.</summary>
    private static MudColor Shift(MudColor color, double amount) => (color.R + color.G + color.B) / 3 < 128 ? color.ColorLighten(amount) : color.ColorDarken(amount);
}
