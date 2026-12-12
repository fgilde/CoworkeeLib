using System;
using System.Globalization;

namespace Coworkee.VisualStudio.Core
{
    /// <summary>The IDE's colours (#rrggbb) and environment font, sent to the host.</summary>
    public sealed class ThemeInfo
    {
        public bool Dark { get; set; }

        public string Accent { get; set; } = "#0078d4";

        public string Background { get; set; } = "#1e1e1e";

        public string Foreground { get; set; } = "#f1f1f1";

        public string Font { get; set; } = "Segoe UI";

        public double FontSize { get; set; } = 9;

        /// <summary>Dark when the relative luminance of the background is below one half.</summary>
        public static bool IsDark(byte r, byte g, byte b) => (0.2126 * Linear(r) + 0.7152 * Linear(g) + 0.0722 * Linear(b)) < 0.5;

        public static string Hex(byte r, byte g, byte b) => string.Format(CultureInfo.InvariantCulture, "#{0:x2}{1:x2}{2:x2}", r, g, b);

        private static double Linear(byte channel)
        {
            var c = channel / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
    }
}
