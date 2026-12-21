using System.Globalization;

namespace Coworkee.Contracts.Localization;

/// <summary>Texts people gave per language ("de", "de-CH"): the one of a culture.</summary>
public static class CultureTexts
{
    /// <summary>The text of <paramref name="culture"/> or the language it belongs to ("de-CH", then "de"); null when there is none.</summary>
    public static string? In(IReadOnlyDictionary<string, string>? texts, CultureInfo culture)
    {
        for (var c = culture; texts is { Count: > 0 } && !string.IsNullOrEmpty(c.Name); c = c.Parent)
        {
            if (texts.TryGetValue(c.Name, out var text) && !string.IsNullOrWhiteSpace(text))
            {
                return text;
            }
        }

        return null;
    }
}
