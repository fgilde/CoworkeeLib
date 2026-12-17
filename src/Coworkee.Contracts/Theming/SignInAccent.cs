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
        var luminance = Luminance(color);
        var onWhite = 1.05 / (luminance + 0.05);
        var onBlack = (luminance + 0.05) / 0.05;
        return onWhite >= onBlack ? "#ffffff" : "#000000";
    }

    /// <summary>
    /// <paramref name="color"/> for links and text on a dark card: as it is when it reaches a WCAG contrast of 4.5:1 there, else mixed with white in
    /// steps of 5 % until it does. The card is taken as <see cref="DarkCard"/>, lighter than the usual dark surfaces, so darker cards only gain.
    /// </summary>
    public static string ReadableOnDark(string color)
    {
        var card = Luminance(DarkCard);
        for (var white = 0; white < 100; white += 5)
        {
            var mixed = Mix(color, white);
            if ((Luminance(mixed) + 0.05) / (card + 0.05) >= 4.5)
            {
                return mixed;
            }
        }

        return "#ffffff";
    }

    /// <summary>The dark surface <see cref="ReadableOnDark"/> measures against (MudBlazor's dark surface).</summary>
    public const string DarkCard = "#373740";

    private static double Luminance(string color) => 0.2126 * Channel(color, 1) + 0.7152 * Channel(color, 3) + 0.0722 * Channel(color, 5);

    private static string Mix(string color, int white) => "#" + string.Concat(new[] { 1, 3, 5 }.Select(at =>
    {
        var c = int.Parse(color.AsSpan(at, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return ((int)Math.Round(c + (255 - c) * white / 100d)).ToString("x2", CultureInfo.InvariantCulture);
    }));

    private static double Channel(string color, int at)
    {
        var c = int.Parse(color.AsSpan(at, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255d;
        return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }

    [GeneratedRegex(@"^#[0-9a-fA-F]{6}\z")]
    private static partial Regex Hex();
}
