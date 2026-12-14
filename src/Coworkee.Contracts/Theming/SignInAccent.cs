using System.Globalization;
using System.Text.RegularExpressions;

namespace Coworkee.Contracts.Theming;

/// <summary>Checks the accent color of a sign-in design (<see cref="SignInLook.Accent"/>) and picks the text color on it.</summary>
public static partial class SignInAccent
{
    public static bool IsValid(string? color) => color is not null && Hex().IsMatch(color);

    /// <summary>White or black, whichever has the higher WCAG contrast on <paramref name="color"/> (ties take white).</summary>
    public static string ContrastText(string color)
    {
        var luminance = 0.2126 * Channel(color, 1) + 0.7152 * Channel(color, 3) + 0.0722 * Channel(color, 5);
        var onWhite = 1.05 / (luminance + 0.05);
        var onBlack = (luminance + 0.05) / 0.05;
        return onWhite >= onBlack ? "#ffffff" : "#000000";
    }

    private static double Channel(string color, int at)
    {
        var c = int.Parse(color.AsSpan(at, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255d;
        return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }

    [GeneratedRegex(@"^#[0-9a-fA-F]{6}\z")]
    private static partial Regex Hex();
}
