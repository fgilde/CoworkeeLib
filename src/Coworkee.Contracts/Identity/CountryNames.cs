using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using Coworkee.Contracts.Localization;

namespace Coworkee.Contracts.Identity;

/// <summary>
/// Country names in the languages the library ships (CLDR, <c>CountryNames.json</c>, generated). The platform's <c>RegionInfo</c> is no source: it gives native names
/// on Windows/NLS and nothing but English or invariant data in a browser's partial ICU.
/// </summary>
internal static class CountryNames
{
    private static readonly Lazy<Dictionary<string, Dictionary<string, string>>> Tables = new(() =>
    {
        using var stream = typeof(CountryNames).Assembly.GetManifestResourceStream("Coworkee.Contracts.CountryNames.json")!;
        return JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(stream)!;
    });

    private static readonly ConcurrentDictionary<string, Dictionary<string, string>> ByCulture = new(StringComparer.OrdinalIgnoreCase);

    public static string Of(string code, CultureInfo culture)
    {
        if (!CountryList.Contains(code))
        {
            return code;
        }

        var table = ByCulture.GetOrAdd(culture.Name, name => Tables.Value.TryGetValue(ShippedCultures.IsTraditionalChinese(name) ? "zh-Hant" : name.Split('-')[0], out var own) ? own : Tables.Value["en"]);
        return table.TryGetValue(code, out var text) ? text : Tables.Value["en"].GetValueOrDefault(code, code);
    }
}
