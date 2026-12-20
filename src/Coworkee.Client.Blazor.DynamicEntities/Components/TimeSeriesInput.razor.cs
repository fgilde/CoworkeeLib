using System.Globalization;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.DynamicEntities;
using Microsoft.AspNetCore.Components;

namespace Coworkee.Client.Blazor.DynamicEntities.Components;

/// <summary>
/// The value of a time series property: a number per month of its period (<see cref="Months"/>, as the server computes them from the record's dates),
/// written as <c>{"2026-01": 12.5}</c>. Without the period's months it shows the months the value has.
/// </summary>
public partial class TimeSeriesInput
{
    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    /// <summary>The stored text: JSON of months with numbers.</summary>
    [Parameter] public string? Value { get; set; }

    [Parameter] public EventCallback<string?> ValueChanged { get; set; }

    /// <summary>The months of the period (<c>yyyy-MM</c>); null: not known (yet).</summary>
    [Parameter] public IReadOnlyList<string>? Months { get; set; }

    [Parameter] public DynamicSeriesAggregate Aggregate { get; set; }

    [Parameter] public string Label { get; set; } = string.Empty;

    [Parameter] public string? HelperText { get; set; }

    [Parameter] public bool ReadOnly { get; set; }

    [Parameter] public string? Error { get; set; }

    private SortedDictionary<string, decimal> Values
    {
        get
        {
            try
            {
                return DynamicSeriesValues.Parse(Value);
            }
            catch (FormatException)
            {
                return new(StringComparer.Ordinal);
            }
        }
    }

    // a month the value has outside the period shows too: the server refuses it, the user clears it here
    private IReadOnlyList<string> Shown => [.. (Months ?? []).Union(Values.Keys).Order(StringComparer.Ordinal)];

    private string? Total => Values is { Count: > 0 } values && DynamicSeriesValues.Aggregate(values, Aggregate) is { } total
        ? (total / 1.0000000000000000000000000000m).ToString(CultureInfo.CurrentCulture)
        : null;

    private string AggregateText => Aggregate switch
    {
        DynamicSeriesAggregate.Average => L["Average"],
        DynamicSeriesAggregate.Last => L["Value of the last month"],
        _ => L["Sum"],
    };

    private decimal? ValueOf(string month) => Values.TryGetValue(month, out var value) ? value / 1.0000000000000000000000000000m : null;

    private static string MonthText(string month) =>
        DateOnly.TryParseExact(month + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day.ToString("MMM yyyy", CultureInfo.CurrentCulture) : month;

    private Task SetAsync(string month, decimal? value)
    {
        var values = Values;
        if (value is { } number)
        {
            values[month] = number;
        }
        else
        {
            values.Remove(month);
        }

        return ValueChanged.InvokeAsync(DynamicSeriesValues.Write(values));
    }
}
