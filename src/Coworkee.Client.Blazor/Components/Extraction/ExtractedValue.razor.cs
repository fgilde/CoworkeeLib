using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Extraction;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.Components.Extraction;

/// <summary>One value of an extraction: an input for its type, and its confidence with the quote and page of the document on hover.</summary>
public partial class ExtractedValue
{
    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    /// <summary>The object that holds the value (the values, or an entry of a list); changed in place.</summary>
    [Parameter, EditorRequired] public JsonObject Owner { get; set; } = null!;

    [Parameter, EditorRequired] public ExtractionField Field { get; set; } = null!;

    /// <summary>The path of the evidence: <c>total</c>, <c>lines[0].amount</c>.</summary>
    [Parameter] public string? Path { get; set; }

    [Parameter] public ExtractionEvidence? Evidence { get; set; }

    [Parameter] public bool ReadOnly { get; set; }

    /// <summary>In a table: no label, smaller.</summary>
    [Parameter] public bool Dense { get; set; }

    /// <summary>The label shown; the field's own label when not set.</summary>
    [Parameter] public string? Label { get; set; }

    [Parameter] public double LowConfidence { get; set; } = ExtractedDataPanel.DefaultLowConfidence;

    [Parameter] public EventCallback Changed { get; set; }

    private bool Low => Evidence?.Confidence < LowConfidence;

    private string Css => $"extracted-value d-flex align-center gap-1{(Low ? " extracted-low" : string.Empty)}";

    private string? LabelText => Dense ? null : Label ?? Field.Label;

    private string? Help => Dense ? null : Field.Description;

    private Variant Variant => Dense ? Variant.Text : Variant.Outlined;

    private Margin Margin => Dense ? Margin.Dense : Margin.Normal;

    private Adornment Adornment => Low ? Adornment.End : Adornment.None;

    private string? AdornmentIcon => Low ? Icons.Material.Outlined.ReportProblem : null;

    private JsonNode? Node => Owner.TryGetPropertyValue(Field.Name, out var node) ? node : null;

    private string? Text => Node switch
    {
        null => null,
        JsonValue value when value.GetValueKind() == JsonValueKind.String => value.GetValue<string>(),
        var other => other.ToJsonString(),
    };

    private decimal? Number => Node switch
    {
        JsonValue value when value.GetValueKind() == JsonValueKind.Number => value.GetValue<decimal>(),
        JsonValue value when value.GetValueKind() == JsonValueKind.String && decimal.TryParse(value.GetValue<string>(), NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed) => parsed,
        _ => null,
    };

    private DateTime? Date => Text is { } text && DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date.Date : null;

    private string? Choice => Node switch
    {
        JsonValue value when value.GetValueKind() == JsonValueKind.True => "true",
        JsonValue value when value.GetValueKind() == JsonValueKind.False => "false",
        _ => null,
    };

    private Task SetText(string? value) => SetAsync(string.IsNullOrEmpty(value) ? null : JsonValue.Create(value));

    private Task SetNumber(decimal? value) => SetAsync(value is { } number ? JsonValue.Create(number) : null);

    private Task SetDate(DateTime? value) => SetAsync(value is { } date ? JsonValue.Create(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) : null);

    private Task SetBoolean(string? value) => SetAsync(value is null ? null : JsonValue.Create(value == "true"));

    private async Task SetAsync(JsonNode? value)
    {
        Owner[Field.Name] = value;
        await Changed.InvokeAsync();
    }
}
