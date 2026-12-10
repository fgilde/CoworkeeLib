using System.Globalization;

namespace Coworkee.Widgets;

internal static class WidgetCulture
{
    /// <summary>The known culture <paramref name="name"/>, else English, else invariant (a bundle with invariant globalization knows no other).</summary>
    public static CultureInfo From(string? name) => Find(name) ?? Find("en") ?? CultureInfo.InvariantCulture;

    private static CultureInfo? Find(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        try
        {
            return CultureInfo.GetCultureInfo(name, predefinedOnly: true);
        }
        catch (CultureNotFoundException)
        {
            return null;
        }
    }
}
