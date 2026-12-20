using System.Globalization;
using System.Text.Json;
using Coworkee.Client.Blazor.Localization;

namespace Coworkee.Client.Blazor.DynamicEntities.Components;

/// <summary>A value a mapping computed (text, number, true/false, date, as JSON) as it reads in the user's language.</summary>
internal static class MappingValues
{
    public static string? Text(object? value, CoworkeeLocalizer l) => value switch
    {
        JsonElement { ValueKind: JsonValueKind.String } text when DateOnly.TryParseExact(text.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) =>
            day.ToString("d", CultureInfo.CurrentCulture),
        JsonElement { ValueKind: JsonValueKind.String } text when text.GetString()!.Length > 10 && DateTimeOffset.TryParse(text.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var time) =>
            time.ToLocalTime().ToString("g", CultureInfo.CurrentCulture),
        JsonElement { ValueKind: JsonValueKind.String } text => text.GetString(),
        JsonElement { ValueKind: JsonValueKind.Number } number => number.GetDecimal().ToString("0.##########", CultureInfo.CurrentCulture),
        JsonElement { ValueKind: JsonValueKind.True } => l["Yes"],
        JsonElement { ValueKind: JsonValueKind.False } => l["No"],
        JsonElement => null,
        null => null,
        _ => Convert.ToString(value, CultureInfo.CurrentCulture),
    };
}
