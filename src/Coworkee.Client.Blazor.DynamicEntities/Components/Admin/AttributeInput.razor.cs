using System.Globalization;
using System.Text.Json;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.DynamicEntities;
using Microsoft.AspNetCore.Components;

namespace Coworkee.Client.Blazor.DynamicEntities.Components.Admin;

/// <summary>
/// One value of an attribute or a constant as JSON: an input of its type (<see cref="Type"/>), or (null) a text that is a number, true/false or
/// text as it reads. No value is JSON null.
/// </summary>
public partial class AttributeInput
{
    private const string Iso = "yyyy-MM-dd";

    /// <summary>JSON null: no value.</summary>
    public static readonly JsonElement None = JsonSerializer.SerializeToElement<object?>(null);

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Parameter] public JsonElement Value { get; set; }

    [Parameter] public EventCallback<JsonElement> ValueChanged { get; set; }

    /// <summary>Null: any kind of value (a constant).</summary>
    [Parameter] public DynamicAttributeType? Type { get; set; }

    [Parameter] public string Label { get; set; } = string.Empty;

    [Parameter] public bool Disabled { get; set; }

    private decimal? Number => Value.ValueKind == JsonValueKind.Number ? Value.GetDecimal() : null;

    private DateTime? Day => Value.ValueKind == JsonValueKind.String && DateOnly.TryParseExact(Value.GetString(), Iso, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
        ? day.ToDateTime(TimeOnly.MinValue)
        : null;

    private string? Text => Value.ValueKind switch
    {
        JsonValueKind.String => Value.GetString(),
        JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => Value.GetRawText(),
        _ => null,
    };

    /// <summary>What a text stands for: without a type a number, true/false, else the text; empty is no value.</summary>
    public static JsonElement Read(string? text, DynamicAttributeType? type)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return None;
        }

        var trimmed = text.Trim();
        return type is null && decimal.TryParse(trimmed, NumberStyles.Number, CultureInfo.InvariantCulture, out var number) ? JsonSerializer.SerializeToElement(number)
            : type is null && bool.TryParse(trimmed, out var flag) ? JsonSerializer.SerializeToElement(flag)
            : JsonSerializer.SerializeToElement(trimmed);
    }

    private Task SetTextAsync(string? text) => ValueChanged.InvokeAsync(Read(text, Type));

    private Task SetAsync(object? value) => ValueChanged.InvokeAsync(value is null ? None : JsonSerializer.SerializeToElement(value));
}
