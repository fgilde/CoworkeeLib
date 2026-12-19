using System.Globalization;
using System.Text.Json;
using Coworkee.Contracts.DynamicEntities;

namespace Coworkee.DynamicEntities.Records;

/// <summary>The value of a time series: a number per month, stored as JSON <c>{"2026-01": 12.5}</c>, months in order.</summary>
internal static class SeriesValues
{
    public static string Month(DateOnly day) => day.ToString("yyyy-MM", CultureInfo.InvariantCulture);

    /// <summary>The months of a stored or sent value; null for none.</summary>
    /// <exception cref="FormatException">It is no object of months with numbers.</exception>
    public static SortedDictionary<string, decimal> Parse(string? text)
    {
        var months = new SortedDictionary<string, decimal>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(text))
        {
            return months;
        }

        try
        {
            using var document = JsonDocument.Parse(text);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new FormatException("A time series is an object of months.");
            }

            foreach (var month in document.RootElement.EnumerateObject())
            {
                if (!DateOnly.TryParseExact(month.Name + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                {
                    throw new FormatException($"'{month.Name}' is no month (yyyy-MM).");
                }

                switch (month.Value.ValueKind)
                {
                    case JsonValueKind.Null:
                        break;
                    case JsonValueKind.Number when month.Value.TryGetDecimal(out var number):
                        months[month.Name] = number;
                        break;
                    case JsonValueKind.String when decimal.TryParse(month.Value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number):
                        months[month.Name] = number;
                        break;
                    default:
                        throw new FormatException($"The value of {month.Name} is no number.");
                }
            }
        }
        catch (JsonException e)
        {
            throw new FormatException(e.Message, e);
        }

        return months;
    }

    /// <summary>The text to store: null without any month.</summary>
    public static string? Write(IReadOnlyDictionary<string, decimal> months) =>
        months.Count == 0 ? null : JsonSerializer.Serialize(new SortedDictionary<string, decimal>(months.ToDictionary(), StringComparer.Ordinal));

    /// <summary>The first day of every month from <paramref name="from"/> to <paramref name="to"/>; null when there are more than <see cref="DynamicTimeSeries.MostMonths"/>.</summary>
    public static IReadOnlyList<DateOnly>? Months(DateOnly from, DateOnly to)
    {
        var months = new List<DateOnly>();
        for (var month = new DateOnly(from.Year, from.Month, 1); month <= to; month = month.AddMonths(1))
        {
            if (months.Count == DynamicTimeSeries.MostMonths)
            {
                return null;
            }

            months.Add(month);
        }

        return months;
    }

    /// <summary>What a formula reads of a series: the aggregate of its months.</summary>
    public static decimal? Aggregate(IReadOnlyDictionary<string, decimal> months, DynamicSeriesAggregate aggregate) => aggregate switch
    {
        DynamicSeriesAggregate.Average => months.Count == 0 ? null : months.Values.Average(),
        DynamicSeriesAggregate.Last => months.Count == 0 ? null : months.OrderBy(m => m.Key, StringComparer.Ordinal).Last().Value,
        _ => months.Values.Sum(),
    };
}
