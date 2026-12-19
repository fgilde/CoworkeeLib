using System.Globalization;
using System.Text.Json;
using Coworkee.Contracts.DynamicEntities;

namespace Coworkee.DynamicEntities.ValueLists;

/// <summary>The values of attributes and constants: typed JSON, plain or one per period.</summary>
internal static class PeriodValues
{
    /// <summary>
    /// How the value lists and constants are stored: as a client sends them (no member is required, null is left out). Not the options of the
    /// definitions, which require what a constructor names.
    /// </summary>
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };

    /// <summary>Whether <paramref name="value"/> is a value of <paramref name="type"/>; null is one of every type. A date is ISO text (<c>2026-01-31</c>).</summary>
    public static bool Fits(DynamicAttributeType type, JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => true,
        JsonValueKind.Number => type == DynamicAttributeType.Number && value.TryGetDecimal(out _),
        JsonValueKind.True or JsonValueKind.False => type == DynamicAttributeType.Boolean,
        JsonValueKind.String => type == DynamicAttributeType.Text || (type == DynamicAttributeType.Date && Date(value.GetString()!) is not null),
        _ => false,
    };

    /// <summary>A constant is a number, a text, true or false, or a date as ISO text.</summary>
    public static bool IsConstant(JsonElement value) => value.ValueKind is JsonValueKind.Number or JsonValueKind.String or JsonValueKind.True or JsonValueKind.False or JsonValueKind.Null
        && (value.ValueKind != JsonValueKind.Number || value.TryGetDecimal(out _));

    /// <summary>The value as a formula reads it: a number, a text, a date or true/false; a text that is a date stays a text for a constant (<paramref name="type"/> null).</summary>
    public static object? Read(JsonElement value, DynamicAttributeType? type) => value.ValueKind switch
    {
        JsonValueKind.Number => value.GetDecimal(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.String when type == DynamicAttributeType.Date => Date(value.GetString()!),
        JsonValueKind.String => value.GetString(),
        _ => null,
    };

    /// <summary>The periods, checked: each value fits, a period starts before it ends, and no two hold on one day. Null when they are fine, else why not.</summary>
    public static string? Check(IReadOnlyList<DynamicPeriodValue>? periods, Func<JsonElement, bool> fits)
    {
        if (periods is null || periods.Any(p => p is null))
        {
            return "A period is missing.";
        }

        if (periods.Any(p => p.From > p.To))
        {
            return "A period ends before it starts.";
        }

        if (periods.Any(p => !fits(p.Value)))
        {
            return "A value of a period is no value of its type.";
        }

        var ordered = periods.OrderBy(p => p.From ?? DateOnly.MinValue).ToList();
        for (var i = 1; i < ordered.Count; i++)
        {
            if ((ordered[i - 1].To ?? DateOnly.MaxValue) >= (ordered[i].From ?? DateOnly.MinValue))
            {
                return "Two periods hold on the same day.";
            }
        }

        return null;
    }

    /// <summary>The value of the period that holds on <paramref name="at"/>; none: undefined (null).</summary>
    public static JsonElement? At(IReadOnlyList<DynamicPeriodValue> periods, DateOnly at) =>
        periods.FirstOrDefault(p => (p.From ?? DateOnly.MinValue) <= at && at <= (p.To ?? DateOnly.MaxValue))?.Value;

    public static IReadOnlyList<DynamicPeriodValue>? Periods(JsonElement value)
    {
        try
        {
            return value.ValueKind == JsonValueKind.Array ? value.Deserialize<List<DynamicPeriodValue>>(Json) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static DateOnly? Date(string text) =>
        DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
}
