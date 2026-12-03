using System.Text.Json;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.DataFilters;
using Coworkee.Contracts.Query;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;
using MudBlazor;

namespace Coworkee.Client.Blazor.Components.DataFilters;

/// <summary>
/// One data filter of a set and layer: the query builder over the set's properties and the switch for single-row reads. The server validates on save;
/// its problem shows here, as does the problem of a stored filter that no longer parses. Saves the query as the builder's JSON, so it can be edited again.
/// A key field (a foreign key such as BrandId) picks rows of the set it points to by their text; the rule keeps their labels.
/// </summary>
public partial class DataFilterEditor : IDisposable
{
    private IReadOnlyList<QueryField> _fields = [];
    private Dictionary<string, DataFilterReferenceDto> _references = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string> _protected = [];
    private QueryGroup _query = new();
    private bool _appliesToDetails = true;
    private string? _problem;
    private string? _loadedSet;
    private DataFilterDto? _loaded;
    private bool _busy;
    private DataFilterPreviewDto? _preview;
    private CancellationTokenSource? _previewCancel;

    [Inject] private ICoworkeeApi Api { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private ILogger<DataFilterEditor> Logger { get; set; } = null!;

    [Inject] private IServiceProvider Services { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Parameter, EditorRequired] public string EntitySet { get; set; } = string.Empty;

    [Parameter, EditorRequired] public DataFilterLayer Layer { get; set; }

    /// <summary>The group or role; null for System and Tenant.</summary>
    [Parameter] public Guid? LayerKey { get; set; }

    /// <summary>The stored filter; null while none exists (saving creates it).</summary>
    [Parameter] public DataFilterDto? Filter { get; set; }

    /// <summary>Shows the filter as text, without saving or removing it.</summary>
    [Parameter] public bool ReadOnly { get; set; }

    /// <summary>Raised after a filter was saved or removed.</summary>
    [Parameter] public EventCallback Changed { get; set; }

    private bool UsesProtected => _query.Rules().Any(r => r.Field is { } name && _protected.Contains(name));

    protected override async Task OnParametersSetAsync()
    {
        var setChanged = _loadedSet != EntitySet;

        // a reload that brings the same filter keeps what the person is typing
        if (!setChanged && Equals(_loaded, Filter))
        {
            return;
        }

        _loaded = Filter;
        _query = Filter is null ? new QueryGroup() : QueryJson.Deserialize(Filter.Query) ?? new QueryGroup();

        // a path through more than one navigation (saved through the API or the assistant) is no field of the list: the server adds it with its type
        if (setChanged)
        {
            _fields = [];
        }

        var deeper = _query.Rules().Select(r => r.Field).OfType<string>()
            .Where(f => f.IndexOfAny(['.', '/']) > 0 && !_fields.Any(k => string.Equals(k.Name, f, StringComparison.OrdinalIgnoreCase)))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (setChanged || deeper.Count > 0)
        {
            _loadedSet = EntitySet;
            await LoadFieldsAsync(deeper);
        }

        AddUnresolvedPaths();
        await LabelKeysAsync();
        _appliesToDetails = Filter?.AppliesToDetails ?? true;
        _problem = null;

        // counted only while someone edits: a list of filters that loads or reloads (any filter change of the tenant) sends no counts
        _previewCancel?.Cancel();
        _preview = null;
    }

    private async Task LoadFieldsAsync(IReadOnlyCollection<string> deeper)
    {
        var fields = await Api.GetDataFilterFieldsAsync(EntitySet, deeper);
        _protected = [.. fields.Where(f => f.Protected).Select(f => f.Name)];
        _references = fields.Where(f => f.Reference is { Text.Count: > 0 }).ToDictionary(f => f.Name, f => f.Reference!, StringComparer.OrdinalIgnoreCase);
        _fields = [.. fields.Select(f => new QueryField(f.Name, f.Protected ? L["{0} (only some users see it)", f.Name] : f.Name, f.Type)
        {
            Nullable = f.Nullable,
            Flags = f.Flags,
            Options = f.Options,
            Lookup = _references.TryGetValue(f.Name, out var reference) ? (text, ct) => PickAsync(reference, text, ct) : null,
        })];
    }

    // a path the model does not have (any more) shows as written, with its operator; the stored filter is reported invalid by the server
    private void AddUnresolvedPaths()
    {
        var missing = _query.Rules()
            .Where(r => r.Field is { Length: > 0 } && !_fields.Any(f => string.Equals(f.Name, r.Field, StringComparison.OrdinalIgnoreCase)))
            .GroupBy(r => r.Field!, StringComparer.OrdinalIgnoreCase)
            .Select(g => new QueryField(g.Key, g.Key, QueryFieldType.Text) { Operators = [.. g.Select(r => r.Operator).Distinct()] })
            .ToList();
        if (missing.Count > 0)
        {
            _fields = [.. _fields, .. missing];
        }
    }

    // keys stored without a label (saved before the picker, or through the API) read as the rows' text, not as Guids
    private async Task LabelKeysAsync()
    {
        foreach (var group in _query.Rules().Where(r => r.Field is not null && _references.ContainsKey(r.Field)).GroupBy(r => _references[r.Field!]))
        {
            var unlabeled = group.SelectMany(r => Keys(r).Where(k => r.Labels?.ContainsKey(k) != true)).Distinct().Where(k => Guid.TryParse(k, out _)).ToList();
            if (unlabeled.Count == 0)
            {
                continue;
            }

            var reference = group.Key;
            var rows = await RowsAsync(reference, $"{reference.Key} in ({string.Join(',', unlabeled)})", unlabeled.Count, CancellationToken.None);
            foreach (var rule in group)
            {
                foreach (var row in rows.Where(o => Keys(rule).Contains(o.Value, StringComparer.OrdinalIgnoreCase)))
                {
                    (rule.Labels ??= [])[row.Value] = row.Label;
                }
            }
        }
    }

    private static IEnumerable<string> Keys(QueryRule rule) => [.. new[] { rule.Value, rule.Value2 }.OfType<string>(), .. rule.Values ?? []];

    // the rows whose text has every word of the search; a pasted key is offered as it is, also when the set cannot be read
    private async Task<IReadOnlyList<QueryOption>> PickAsync(DataFilterReferenceDto reference, string? text, CancellationToken cancellationToken)
    {
        var words = (text ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var rows = await RowsAsync(reference, ODataFilter.And([.. words.Select(w => ODataFilter.Search(w, reference.Text))]), 50, cancellationToken);
        return Guid.TryParse(text?.Trim(), out var key) && !rows.Any(r => string.Equals(r.Value, key.ToString(), StringComparison.OrdinalIgnoreCase))
            ? [.. rows, new QueryOption(key.ToString(), key.ToString())]
            : rows;
    }

    private async Task<IReadOnlyList<QueryOption>> RowsAsync(DataFilterReferenceDto reference, string? filter, int top, CancellationToken cancellationToken)
    {
        if (Services.GetService(typeof(IODataClient)) is not IODataClient odata)
        {
            return [];
        }

        try
        {
            var query = new ODataQuery
            {
                Filter = filter,
                Select = string.Join(',', [reference.Key, .. reference.Text]),
                OrderBy = string.Join(',', reference.Text),
                Top = top,
                Count = false,
            };
            var page = await odata.QueryAsync<JsonElement>(reference.EntitySet, query, cancellationToken);
            return [.. page.Items.Select(row => new QueryOption(
                row.GetProperty(reference.Key).ToString(),
                string.Join(' ', reference.Text.Select(t => row.TryGetProperty(t, out var value) && value.ValueKind != JsonValueKind.Null ? value.ToString() : null).OfType<string>())
                    is { Length: > 0 } label ? label : row.GetProperty(reference.Key).ToString()))];
        }
        catch (Exception exception) when (exception is ApiException or HttpRequestException or JsonException or KeyNotFoundException)
        {
            // the set is not readable for this administrator: keys stay as they are, a pasted one can still be picked
            Logger.LogDebug(exception, "Rows of {Set} for a data filter key not read", reference.EntitySet);
            return [];
        }
    }

    private void QueryChanged(QueryGroup query)
    {
        _query = query;
        _ = PreviewAsync(TimeSpan.FromMilliseconds(400));
    }

    /// <summary>Counts the rows the draft lets through, after the last edit; an invalid draft (400) shows no line.</summary>
    private async Task PreviewAsync(TimeSpan delay)
    {
        // cancelled, not disposed: an older run may still read its token
        _previewCancel?.Cancel();
        var cancel = _previewCancel = new CancellationTokenSource();
        var token = cancel.Token;
        _preview = null;
        if (!_query.Rules().Any())
        {
            return;
        }

        try
        {
            if (delay > TimeSpan.Zero)
            {
                await Task.Delay(delay, Services.GetService(typeof(TimeProvider)) as TimeProvider ?? TimeProvider.System, token);
            }

            var preview = await Api.PreviewDataFilterAsync(new PreviewDataFilterRequest(EntitySet, Layer, LayerKey, QueryJson.Serialize(_query)), token);
            if (!token.IsCancellationRequested)
            {
                _preview = preview;
                await InvokeAsync(StateHasChanged);
            }
        }
        catch (Exception exception)
        {
            // superseded, closed, invalid (400) or unreachable: the preview is only a hint, no line
            Logger.LogDebug(exception, "Data filter preview skipped");
        }
    }

    public void Dispose() => _previewCancel?.Cancel();

    private async Task SaveAsync()
    {
        _busy = true;
        try
        {
            await Api.SaveDataFilterAsync(new SaveDataFilterRequest(EntitySet, Layer, LayerKey, QueryJson.Serialize(_query), _appliesToDetails));
            _problem = null;
            Snackbar.Add(L["Filter saved"], Severity.Success);
            await Changed.InvokeAsync();
        }
        catch (ApiException exception)
        {
            _problem = exception.Message;
        }
        finally
        {
            _busy = false;
        }
    }

    private async Task RemoveAsync()
    {
        if (Filter is not null && await Snackbar.RunAsync(() => Api.DeleteDataFilterAsync(Filter.Id), L["Filter removed"]))
        {
            await Changed.InvokeAsync();
        }
    }
}
