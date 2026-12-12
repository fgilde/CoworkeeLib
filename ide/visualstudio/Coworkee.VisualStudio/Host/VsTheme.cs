using System.Drawing;
using System.Globalization;
using System.Windows;
using Coworkee.VisualStudio.Core;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;

namespace Coworkee.VisualStudio.Host
{
    /// <summary>The colours and environment font of the current VS theme, for the host's MudBlazor theme.</summary>
    internal static class VsTheme
    {
        public static ThemeInfo Current()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var background = VSColorTheme.GetThemedColor(EnvironmentColors.ToolWindowBackgroundColorKey);
            var theme = new ThemeInfo
            {
                Dark = ThemeInfo.IsDark(background.R, background.G, background.B),
                Background = Hex(background),
                Foreground = Hex(VSColorTheme.GetThemedColor(EnvironmentColors.ToolWindowTextColorKey)),
                Accent = Hex(VSColorTheme.GetThemedColor(EnvironmentColors.SystemHighlightColorKey)),
            };

            if (Application.Current?.TryFindResource(VsFonts.EnvironmentFontFamilyKey) is System.Windows.Media.FontFamily family)
            {
                theme.Font = family.Source;
            }

            // WPF sizes are device independent pixels; the host takes points
            if (Application.Current?.TryFindResource(VsFonts.EnvironmentFontSizeKey) is double size)
            {
                theme.FontSize = System.Math.Round(size * 0.75, 1);
            }

            return theme;
        }

        public static System.Windows.Media.Color Background()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var color = VSColorTheme.GetThemedColor(EnvironmentColors.ToolWindowBackgroundColorKey);
            return System.Windows.Media.Color.FromRgb(color.R, color.G, color.B);
        }

        /// <summary>The two-letter language of VS's UI; the host falls back to English when it does not have it.</summary>
        public static string Language => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;

        private static string Hex(Color color) => ThemeInfo.Hex(color.R, color.G, color.B);
    }
}
