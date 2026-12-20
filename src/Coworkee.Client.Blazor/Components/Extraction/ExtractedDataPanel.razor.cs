using System.Text.Json;
using System.Text.Json.Nodes;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Extraction;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Realtime;
using Coworkee.Contracts.Extraction;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.Components.Extraction;

/// <summary>
/// The data extracted from one document with one schema (Coworkee.Extraction): starts the extraction, shows it running and its fields when done, each with its
/// confidence and, on hover, the quote and page it came from; uncertain values stand out. Users with the permission correct the values, which are kept next to
/// the extracted ones. Changes by others and the end of a running extraction appear live.
/// </summary>
public partial class ExtractedDataPanel : IAsyncDisposable
{
    /// <summary>Values the AI is less sure of than this stand out.</summary>
    public const double DefaultLowConfidence = 0.7;

    private ExtractionAvailabilityDto? _status;
    private DocumentExtraction? _extraction;
    private JsonObject? _values;
    private bool _dirty;
    private bool _busy;
    private (string, string, string)? _loaded;
    private IAsyncDisposable? _subscription;

    [Inject] private IExtractionApi Api { get; set; } = null!;

    [Inject] private RealtimeClient Realtime { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    /// <summary>The kind of document, as registered with <c>AddDocumentSource</c>: <c>file</c>, or one of the app's own.</summary>
    [Parameter, EditorRequired] public string SourceKind { get; set; } = string.Empty;

    [Parameter, EditorRequired] public string SourceId { get; set; } = string.Empty;

    /// <summary>The key of a schema registered with <c>AddDocumentExtraction(e =&gt; e.AddSchema(...))</c>, or <c>auto</c>.</summary>
    [Parameter, EditorRequired] public string SchemaKey { get; set; } = string.Empty;

    /// <summary>Shown above the fields; the title of the schema when not set.</summary>
    [Parameter] public string? Title { get; set; }

    /// <summary>Only shows the values: no extracting and no corrections, whatever the user may do.</summary>
    [Parameter] public bool ReadOnly { get; set; }

    /// <summary>Lets users with the permission to correct change the values.</summary>
    [Parameter] public bool AllowCorrections { get; set; } = true;

    [Parameter] public double LowConfidence { get; set; } = DefaultLowConfidence;

    /// <summary>The label of a field in the user's language (a host that knows the fields better than the schema); null keeps the schema's label.</summary>
    [Parameter] public Func<ExtractionField, string?>? FieldLabel { get; set; }

    private string LabelOf(ExtractionField field) => FieldLabel?.Invoke(field) ?? field.Label;

    /// <summary>Raised when an extraction finished, was started again or corrected.</summary>
    [Parameter] public EventCallback<DocumentExtraction> Changed { get; set; }

    private bool CanRun => !ReadOnly && _status is { CanRun: true, Ai: true };

    private bool Editable => !ReadOnly && AllowCorrections && _status is { CanCorrect: true } && _extraction is { Status: ExtractionStatus.Done };

    private string StatusName => _status is null ? "loading" : _extraction?.Status.ToString().ToLowerInvariant() ?? "none";

    private int LowCount => _extraction?.Evidence.Count(e => e.Confidence < LowConfidence) ?? 0;

    protected override async Task OnParametersSetAsync()
    {
        if (_loaded != (SourceKind, SourceId, SchemaKey))
        {
            _loaded = (SourceKind, SourceId, SchemaKey);
            await UnsubscribeAsync();
            _status = null;
            _extraction = null;
            await Snackbar.RunAsync(async () => _status = await Api.StatusAsync());
            if (_status is { CanView: true })
            {
                _subscription = await Realtime.SubscribeAsync(ExtractionTopics.Source(SourceKind, SourceId), _ => ReloadAsync());
                await LoadAsync();
            }
        }
    }

    public async ValueTask DisposeAsync() => await UnsubscribeAsync();

    private async Task UnsubscribeAsync()
    {
        if (_subscription is not null)
        {
            await _subscription.DisposeAsync();
            _subscription = null;
        }
    }

    private async Task LoadAsync()
    {
        DocumentExtraction? extraction = null;
        if (await Snackbar.RunAsync(async () => extraction = await Api.GetAsync(SourceKind, SourceId, SchemaKey)))
        {
            Show(extraction);
        }
    }

    // a change on the topic of the document: another schema, or this one; unsaved corrections stay until saved or discarded
    private async Task ReloadAsync()
    {
        var before = _extraction;
        DocumentExtraction? extraction = null;
        if (!await Snackbar.RunAsync(async () => extraction = await Api.GetAsync(SourceKind, SourceId, SchemaKey)))
        {
            return;
        }

        if (_dirty && extraction?.Status == ExtractionStatus.Done && extraction.Id == before?.Id && extraction.FinishedAt == before?.FinishedAt)
        {
            _extraction = extraction;
        }
        else
        {
            Show(extraction);
        }

        await InvokeAsync(StateHasChanged);
        if (extraction is not null && (extraction.Status != before?.Status || extraction.ReviewedAt != before?.ReviewedAt))
        {
            await Changed.InvokeAsync(extraction);
        }
    }

    private void Show(DocumentExtraction? extraction)
    {
        _extraction = extraction;
        _values = extraction?.Current is { ValueKind: JsonValueKind.Object } current ? JsonNode.Parse(current.GetRawText())!.AsObject() : null;
        if (extraction is { Status: ExtractionStatus.Done } && _values is null)
        {
            _values = [];
        }

        _dirty = false;
    }

    private Task ExtractAsync() => StartAsync(again: false);

    private async Task ExtractAgainAsync()
    {
        if ((_extraction?.Corrected is not null || _dirty)
            && !await Dialogs.ConfirmAsync(L["Extract again"], L["The document is read again and its corrected values are replaced by the new result."], L["Extract again"], L["Cancel"],
                Icons.Material.Outlined.Refresh))
        {
            return;
        }

        await StartAsync(again: true);
    }

    private async Task StartAsync(bool again)
    {
        _busy = true;
        try
        {
            DocumentExtraction? started = null;
            if (await Snackbar.RunAsync(async () => started = await Api.StartAsync(SourceKind, SourceId, SchemaKey, again)))
            {
                Show(started);
                await Changed.InvokeAsync(started!);
            }
        }
        finally
        {
            _busy = false;
        }
    }

    private async Task SaveAsync()
    {
        if (_values is null)
        {
            return;
        }

        _busy = true;
        try
        {
            DocumentExtraction? saved = null;
            var values = JsonSerializer.SerializeToElement(_values);
            if (await Snackbar.RunAsync(async () => saved = await Api.SaveCorrectionsAsync(SourceKind, SourceId, SchemaKey, values), L["Corrections saved."]))
            {
                Show(saved);
                await Changed.InvokeAsync(saved!);
            }
        }
        finally
        {
            _busy = false;
        }
    }

    private void Discard() => Show(_extraction);

    private void Touch() => _dirty = true;

    private ExtractionEvidence? Evidence(string path) => _extraction?.EvidenceOf(path);

    private static List<JsonObject> Rows(JsonObject values, ExtractionField field) =>
        values[field.Name] is JsonArray items ? [.. items.OfType<JsonObject>()] : [];

    private void AddRow(JsonObject values, ExtractionField field)
    {
        if (values[field.Name] is not JsonArray items)
        {
            values[field.Name] = items = [];
        }

        var row = new JsonObject();
        foreach (var column in field.Fields ?? [])
        {
            row[column.Name] = null;
        }

        items.Add(row);
        Touch();
    }

    private void RemoveRow(JsonObject values, ExtractionField field, int index)
    {
        if (values[field.Name] is JsonArray items && Rows(values, field) is { } rows && index < rows.Count)
        {
            items.Remove(rows[index]);
            Touch();
        }
    }

    private string Origin(DocumentExtraction extraction)
    {
        var when = (extraction.ReviewedAt ?? extraction.FinishedAt)?.ToLocalTime().ToString("g", System.Globalization.CultureInfo.CurrentCulture);
        return extraction.ReviewedAt is not null
            ? L["Corrected {0}", when ?? string.Empty]
            : extraction.Model is { Length: > 0 } model ? L["Extracted {0} by {1}", when ?? string.Empty, model] : L["Extracted {0}", when ?? string.Empty];
    }
}
