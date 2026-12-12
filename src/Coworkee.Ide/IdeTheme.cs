using System.Globalization;
using MudBlazor;

namespace Coworkee.Ide;

/// <summary>The IDE's colours (#rrggbb) and editor font; what the IDE did not send keeps MudBlazor's defaults.</summary>
public sealed record IdeTheme(bool Dark, string? Accent = null, string? Background = null, string? Foreground = null, string? Font = null, double? FontSize = null)
{
    /// <summary>This theme with every field <paramref name="change"/> sets; <see cref="Dark"/> always from <paramref name="change"/>.</summary>
    public IdeTheme With(IdeTheme? change) => change is null
        ? this
        : new(change.Dark, change.Accent ?? Accent, change.Background ?? Background, change.Foreground ?? Foreground, change.Font ?? Font, change.FontSize ?? FontSize);

    public MudTheme ToMudTheme()
    {
        var theme = new MudTheme();
        Palette palette = Dark ? theme.PaletteDark : theme.PaletteLight;
        if (Accent is not null)
        {
            palette.Primary = Accent;
            palette.Secondary = Accent;
        }

        if (Background is not null)
        {
            palette.Background = Background;
            palette.Surface = Background;
            palette.AppbarBackground = Background;
            palette.DrawerBackground = Background;
        }

        if (Foreground is not null)
        {
            palette.TextPrimary = Foreground;
            palette.AppbarText = Foreground;
            palette.DrawerText = Foreground;
        }

        if (Font is not null)
        {
            theme.Typography.Default.FontFamily = [Font, "sans-serif"];
        }

        if (FontSize is { } size)
        {
            // the IDE gives points; 1pt = 4/3 px
            theme.Typography.Default.FontSize = (size * 4 / 3).ToString("0.##", CultureInfo.InvariantCulture) + "px";
        }

        return theme;
    }
}
