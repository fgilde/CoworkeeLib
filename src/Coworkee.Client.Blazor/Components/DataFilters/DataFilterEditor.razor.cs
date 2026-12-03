using Coworkee.Client.Blazor.Api;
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
    private FilterFields? _filterFields;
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

        var deeper = FilterFields.DeeperPaths(_fields, _query);
        if (setChanged || deeper.Count > 0)
        {
            _loadedSet = EntitySet;
            await LoadFieldsAsync(deeper);
        }

        _fields = FilterFields.WithUnresolved(_fields, _query);
        await FieldsHelper.LabelKeysAsync(_query);
        _appliesToDetails = Filter?.AppliesToDetails ?? true;
        _problem = null;

        // counted only while someone edits: a list of filters that loads or reloads (any filter change of the tenant) sends no counts
        _previewCancel?.Cancel();
        _preview = null;
    }

    private FilterFields FieldsHelper => _filterFields ??= new FilterFields(Services, L, Logger);

    private async Task LoadFieldsAsync(IReadOnlyCollection<string> deeper)
    {
        var fields = await Api.GetDataFilterFieldsAsync(EntitySet, deeper);
        _protected = [.. fields.Where(f => f.Protected).Select(f => f.Name)];
        _fields = FieldsHelper.Of(fields);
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
