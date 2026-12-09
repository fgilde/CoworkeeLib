using System.ComponentModel;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Coworkee.Contracts.Realtime;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Widgets.Library;

/// <summary>
/// <c>cw-data-table</c>: the rows of an OData set, a page at a time, sortable by a click on a header. A click on a row emits <see cref="RowSelected"/>
/// with the row's key: <c>Id</c> is always read, and shown only when <see cref="Columns"/> lists it. Signed in, it reloads when the set's rows change.
/// </summary>
[WidgetCssPart("cw-data-table__title")]
[WidgetCssPart("cw-data-table__row")]
[WidgetCssPart("cw-data-table__pager")]
public partial class CwDataTable
{
    private static readonly TableData<JsonElement> Empty = new() { Items = [], TotalItems = 0 };

    private MudTable<JsonElement>? _table;
    private string[] _columns = [];
    private string? _query;
    private HttpStatusCode? _status;
    private bool _failed;
    private bool _signedIn;
    private IReadOnlyDictionary<string, string>? _sets;
    private IAsyncDisposable? _follow;

    [Inject] private IWidgetSession Session { get; set; } = default!;

    [Parameter, EditorRequired, Description("The OData set, e.g. Products")] public string Set { get; set; } = "";

    [Parameter, Description("Comma separated columns, e.g. Name,Price; empty: every column")] public string? Columns { get; set; }

    [Parameter, Description("An OData $filter, e.g. Price gt 5")] public string? Filter { get; set; }

    [Parameter, Description("An OData $orderby, e.g. Name desc")] public string? OrderBy { get; set; }

    [Parameter, Description("Rows per page")] public int PageSize { get; set; } = 10;

    [Parameter, Description("Compact rows")] public bool Dense { get; set; }

    [Parameter, Description("A heading above the table")] public string? Title { get; set; }

    private int[] PageSizes => [.. new[] { PageSize, 10, 25, 50, 100 }.Where(s => s > 0).Distinct().Order()];

    // the app's "{0}-{1} of {2}" in MudBlazor's placeholders
    private string InfoFormat => MudText("MudDataGridPager_InfoFormat") is { } format
        ? string.Format(Culture, format, "{first_item}", "{last_item}", "{all_items}")
        : "{first_item}-{last_item} of {all_items}";

    // MudBlazor's own text when the app has no translation
    private string? MudText(string key) => L[key] is { ResourceNotFound: false } text ? text.Value : null;

    protected override void OnInitialized() => _signedIn = Session.IsSignedIn;

    protected override async Task OnParametersSetAsync()
    {
        var query = $"{Set}|{Columns}|{Filter}|{OrderBy}";
        if (_query == query) return;
        var setChanged = _query is not null && !_query.StartsWith(Set + "|", StringComparison.Ordinal);
        _query = query;
        _columns = LibraryWidgetData.Names(Columns);
        if (_table is null) return; // the table loads on its first render
        if (setChanged)
        {
            if (_follow is not null) await _follow.DisposeAsync();
            _follow = null;
            await FollowAsync();
        }

        await _table.ReloadServerData();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        await base.OnAfterRenderAsync(firstRender);
        if (firstRender) await FollowAsync();
    }

    protected override async Task OnSessionChangedAsync()
    {
        if (Session.IsSignedIn == _signedIn) return; // a refused key: the access line follows the session itself
        _signedIn = Session.IsSignedIn;
        await FollowAsync();
        if (_table is not null) await _table.ReloadServerData();
    }

    // ponytail: every change of the type reloads the page; debounce if bulk changes flood the table
    private async Task FollowAsync()
    {
        if (_follow is not null || !Session.IsSignedIn || string.IsNullOrEmpty(Set)) return;
        _sets ??= await LibraryWidgetData.SetsAsync(Api);
        if (_sets is null || !_sets.TryGetValue(Set, out var type)) return;
        _follow = await SubscribeAsync(RealtimeTopics.Type(type), () => _table?.ReloadServerData() ?? Task.CompletedTask);
    }

    private async Task<TableData<JsonElement>> LoadAsync(TableState state, CancellationToken cancellationToken)
    {
        var (status, failed, columns) = (_status, _failed, _columns);
        try
        {
            return await ReadAsync(state, cancellationToken);
        }
        finally
        {
            if (status != _status || failed != _failed || columns != _columns) StateHasChanged();
        }
    }

    private async Task<TableData<JsonElement>> ReadAsync(TableState state, CancellationToken cancellationToken)
    {
        _failed = false;
        _status = null;
        if (IsAnonymous)
        {
            _status = HttpStatusCode.Unauthorized; // nothing to ask the API: the access line asks to sign in
            return Empty;
        }

        var sort = state.SortDirection == SortDirection.None || string.IsNullOrEmpty(state.SortLabel)
            ? OrderBy
            : state.SortLabel + (state.SortDirection == SortDirection.Descending ? " desc" : " asc");
        var url = "odata/" + Uri.EscapeDataString(Set) + LibraryWidgetData.Query(
            ("$select", Select(Columns)), ("$filter", Filter), ("$orderby", sort),
            ("$top", state.PageSize.ToString(Culture)), ("$skip", (state.Page * state.PageSize).ToString(Culture)), ("$count", "true"));
        try
        {
            using var response = await Api.GetAsync(url, cancellationToken);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                _status = response.StatusCode;
                return Empty;
            }

            response.EnsureSuccessStatusCode();
            var page = await response.Content.ReadFromJsonAsync(CoworkeeWidgetsJson.Default.JsonElement, cancellationToken);
            List<JsonElement> rows = page.ValueKind == JsonValueKind.Object && page.TryGetProperty("value", out var value) && value.ValueKind == JsonValueKind.Array
                ? [.. value.EnumerateArray().Select(r => r.Clone())]
                : [];
            if (string.IsNullOrWhiteSpace(Columns) && rows.Count > 0 && LibraryWidgetData.Properties(rows[0]) is var properties && !properties.SequenceEqual(_columns))
                _columns = properties;
            var total = page.ValueKind == JsonValueKind.Object && page.TryGetProperty("@odata.count", out var count) && count.TryGetInt32(out var all) ? all : rows.Count;
            return new TableData<JsonElement> { Items = rows, TotalItems = total };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Empty; // a newer load replaced this one
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or NotSupportedException)
        {
            _failed = true;
            return Empty;
        }
    }

    // the key is read even when it is not a column, so a click can still select the row
    internal static string Select(string? columns) =>
        LibraryWidgetData.Names(columns) is { Length: > 0 } names
            ? string.Join(',', names.Any(n => string.Equals(n, "Id", StringComparison.OrdinalIgnoreCase)) ? names : [.. names, "Id"])
            : "";

    private Task SelectAsync(TableRowClickEventArgs<JsonElement> click) =>
        click.Item is { ValueKind: JsonValueKind.Object } row && LibraryWidgetData.Key(row) is { } id ? Emit(new RowSelected(Set, id, row)).AsTask() : Task.CompletedTask;
}
