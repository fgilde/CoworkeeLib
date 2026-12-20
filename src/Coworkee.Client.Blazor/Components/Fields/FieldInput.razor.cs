using System.Globalization;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.Components.Fields;

/// <summary>
/// One input for a value whose kind is known only at runtime (a user field, a property of a schema). The value by <see cref="Kind"/>: a
/// <see cref="string"/> for the texts and a choice, <see cref="decimal"/> for a number, <see cref="long"/> for an integer, <see cref="DateOnly"/>
/// for a date, <see cref="DateTimeOffset"/> for a date with time, <see cref="bool"/> for a switch; null without a value. Works as a MudEx
/// <c>RenderWith</c> editor.
/// </summary>
public partial class FieldInput
{
    [Parameter] public FieldInputKind Kind { get; set; }

    [Parameter] public object? Value { get; set; }

    [Parameter] public EventCallback<object?> ValueChanged { get; set; }

    [Parameter] public string Label { get; set; } = string.Empty;

    [Parameter] public string? HelperText { get; set; }

    [Parameter] public bool Required { get; set; }

    [Parameter] public bool ReadOnly { get; set; }

    [Parameter] public decimal? Min { get; set; }

    [Parameter] public decimal? Max { get; set; }

    [Parameter] public int? MaxLength { get; set; }

    /// <summary>What a <see cref="FieldInputKind.Choice"/> offers; the labels as they show.</summary>
    [Parameter] public IReadOnlyList<(string Value, string Label)>? Choices { get; set; }

    /// <summary>What is wrong with the value; shown under the input.</summary>
    [Parameter] public string? Error { get; set; }

    private string? Text => Value as string ?? (Value is null ? null : Convert.ToString(Value, CultureInfo.InvariantCulture));

    private decimal? Number => Value switch
    {
        null => null,
        // without the zeros a database column's scale adds: 12.50000000 shows as 12.5
        decimal number => number / 1.0000000000000000000000000000m,
        IConvertible other when decimal.TryParse(other.ToString(CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) => number,
        _ => null,
    };

    private long? Whole => Number is { } number ? (long)number : null;

    private bool Flag => Value is true;

    private DateTime? Day => Value switch
    {
        DateOnly day => day.ToDateTime(TimeOnly.MinValue),
        DateTime day => day,
        DateTimeOffset day => day.LocalDateTime,
        _ => null,
    };

    // the note under a switch, which has no helper text of its own: the problem, else the helper text
    private string? Note => Error ?? HelperText;

    private InputType InputType => Kind switch
    {
        FieldInputKind.Phone => InputType.Telephone,
        FieldInputKind.Email => InputType.Email,
        FieldInputKind.Url => InputType.Url,
        _ => InputType.Text,
    };

    private Task SetAsync(object? value) => ValueChanged.InvokeAsync(value is string { Length: 0 } ? null : value);
}
