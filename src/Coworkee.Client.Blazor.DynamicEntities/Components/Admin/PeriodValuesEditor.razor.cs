using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.DynamicEntities;
using Microsoft.AspNetCore.Components;

namespace Coworkee.Client.Blazor.DynamicEntities.Components.Admin;

/// <summary>Values per period (from, to, value; an open end is empty): an attribute per period or a constant.</summary>
public partial class PeriodValuesEditor
{
    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    // a date picker fills its flex item: this box keeps it wide enough for a whole date beside its buttons, the value takes the rest of the row
    private const string DateStyle = "width:210px;flex:none";

    [Parameter] public IReadOnlyList<DynamicPeriodValue> Value { get; set; } = [];

    [Parameter] public EventCallback<IReadOnlyList<DynamicPeriodValue>> ValueChanged { get; set; }

    /// <summary>Null: any kind of value (a constant).</summary>
    [Parameter] public DynamicAttributeType? Type { get; set; }

    [Parameter] public string Label { get; set; } = string.Empty;

    private static DateOnly? Day(DateTime? day) => day is { } d ? DateOnly.FromDateTime(d) : null;

    private Task SetAsync(int index, DynamicPeriodValue period) => ValueChanged.InvokeAsync([.. Value.Select((p, i) => i == index ? period : p)]);

    private Task RemoveAsync(int index) => ValueChanged.InvokeAsync([.. Value.Where((_, i) => i != index)]);

    // the next period starts after the last one ends
    private Task AddAsync() =>
        ValueChanged.InvokeAsync([.. Value, new DynamicPeriodValue(Value.LastOrDefault()?.To?.AddDays(1), null, AttributeInput.None)]);
}
