using Microsoft.JSInterop;
using System.Web;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data.Import;
using Coworkee.Client.Blazor.Data;
using Coworkee.Contracts.Data;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;

namespace Coworkee.Client.Blazor.Components.Data;

public partial class CoworkeeDataTable<T> : IDisposable
{
    private readonly FacetSelection _selection = new();
    private MudDataGrid<T>? _grid;
    private IReadOnlyList<FacetGroupDto> _facets = [];
    private string? _search;
    private HashSet<T> _selected = [];
    private string? _orderBy;
    private DataTableState? _pendingLayout;
    // the values of our key this table navigated to and the address has not shown yet
    private readonly List<string?> _written = [];
    private IReadOnlyList<string> _declaredOrder = [];
    private bool? _dense;
    private string? _activeView;
    private bool _holdRows;
    private DataTableTotal? _total;

    [Inject] private IServiceProvider Services { get; set; } = null!;

    // the rows follow the user's group selection
    private Groups.GroupScopeState? GroupScope => Services.GetService<Groups.GroupScopeState>();

    private Theming.CoworkeeTheme Theme => Themes?.Theme ?? Theming.CoworkeeTheme.Default;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private NavigationManager Nav { get; set; } = null!;

    [Inject] private ITableViewStore Views { get; set; } = null!;

    [Inject] private FileDownloader Downloader { get; set; } = null!;

    [Inject] private Localization.CoworkeeLocalizer L { get; set; } = null!;

    [Parameter] public bool Exportable { get; set; } = true;

    [Parameter] public string ExportFileName { get; set; } = "export";

    /// <summary>Columns a server export writes after the visible ones, e.g. the dynamic columns of the set (field, header).</summary>
    [Parameter] public IReadOnlyList<(string Field, string? Header)> ExtraExportColumns { get; set; } = [];

    /// <summary>Keeps search and facets in the URL, so the page can be reloaded, bookmarked and shared as it is.</summary>
    [Parameter] public bool UrlState { get; set; } = true;

    /// <summary>Query parameter for <see cref="UrlState"/>; defaults to the entity set. Set it when a page has two tables of one set.</summary>
    [Parameter] public string? StateKey { get; set; }

    [Parameter] public bool SavedViews { get; set; } = true;

    [Parameter] public bool ColumnChooser { get; set; } = true;

    /// <summary>Rows group by columns chosen in the group menu or dragged onto the zone above the headers; the groups cover the whole result.</summary>
    [Parameter] public bool Groupable { get; set; } = true;

    /// <summary>Column headers can be dragged to reorder the columns.</summary>
    [Parameter] public bool ReorderableColumns { get; set; } = true;

    [Parameter] public bool ResizableColumns { get; set; } = true;

    /// <summary>A button that switches between compact and comfortable rows.</summary>
    [Parameter] public bool DensityToggle { get; set; } = true;

    /// <summary>An Import button that opens the import wizard for the entity set (AddODataImport on the server).</summary>
    [Parameter] public bool Importable { get; set; }

    [Parameter] public string? ImportPermission { get; set; }

    [Parameter] public string CreateText { get; set; } = "New";

    [Parameter] public string? CreatePermission { get; set; }

    [Parameter] public string? EditPermission { get; set; }

    [Parameter] public string? DeletePermission { get; set; }

    [Parameter] public EventCallback OnCreate { get; set; }

    [Parameter] public EventCallback<T> OnEdit { get; set; }

    [Parameter] public Func<IReadOnlyCollection<T>, Task>? OnDelete { get; set; }

    [Parameter] public Func<T, string>? DescribeItem { get; set; }

    [Inject] private IODataClient OData { get; set; } = null!;

    /// <summary>The OData set the rows come from; also names the table's saved views and URL state.</summary>
    [Parameter, EditorRequired] public string EntitySet { get; set; } = string.Empty;

    /// <summary>Rows from somewhere else than <see cref="EntitySet"/>, e.g. a local store; Excel export and import stay with OData sets.</summary>
    [Parameter] public ITableDataSource<T>? DataSource { get; set; }

    [Parameter] public RenderFragment? Columns { get; set; }

    [Parameter] public RenderFragment? ToolBarContent { get; set; }

    /// <summary>Details below a row, opened with the arrow in the first column.</summary>
    [Parameter] public RenderFragment<CellContext<T>>? ChildRowContent { get; set; }

    /// <summary>The OData paths the search box looks in; empty: those the set declares on the server (AddODataEntity SearchFields, AddGlobalSearch, ISearchable).</summary>
    [Parameter] public IReadOnlyCollection<string> SearchFields { get; set; } = [];

    /// <summary>Off: no search box, also when the set declares search fields.</summary>
    [Parameter] public bool Searchable { get; set; } = true;

    [Parameter] public string SearchPlaceholder { get; set; } = "Search";

    [Parameter] public bool Facets { get; set; } = true;

    [Parameter] public string? Filter { get; set; }

    [Parameter] public string? Expand { get; set; }

    [Parameter] public bool MultiSelection { get; set; }

    [Parameter] public int PageSize { get; set; } = 25;

    [Parameter] public string NoRecordsText { get; set; } = "Nothing found.";

    [Parameter] public EventCallback<HashSet<T>> SelectedItemsChanged { get; set; }

    /// <summary>After each page arrived, e.g. to load details for the visible rows in one call.</summary>
    [Parameter] public EventCallback<IReadOnlyList<T>> OnLoaded { get; set; }

    public FacetSelection Selection => _selection;

    public string? CurrentFilter => ODataFilter.And(Filter, _selection.ToFilter(), ColumnFilter, AdvancedFilterText, ODataFilter.Search(_search, Searched));

    private string? _lastFilter;

    private IReadOnlyCollection<string> _declaredSearch = [];

    private IReadOnlyCollection<string> Searched => !Searchable ? [] : SearchFields.Count > 0 ? SearchFields : _declaredSearch;

    // a local copy answers at once: the search follows the typing closely; the server gets fewer queries
    private int SearchDebounce => DataSource is null && Services.GetService<IClientDataCache>()?.AnswersLocally(EntitySet) == true ? 90 : 300;

    private string Key => StateKey ?? EntitySet.ToLowerInvariant();

    private bool Dense => _dense ?? Density.Dense;

    /// <summary>Search, facets, column filters and what differs from the declared layout.</summary>
    public DataTableState CurrentState
    {
        get
        {
            var filters = new DataTableState(_search, [.. _selection.All], [])
            {
                Advanced = _advanced.IsEmpty ? null : _advanced,
                FacetViews = _facetViews.Count == 0 ? null : new Dictionary<string, FacetView>(_facetViews),
            };
            if (_grid is null)
            {
                return filters;
            }

            var state = DataGridLayout<T>.Capture(_grid, filters);
            return state with
            {
                ColumnOrder = state.ColumnOrder!.SequenceEqual(_declaredOrder) ? null : state.ColumnOrder,
                PageSize = _grid.RowsPerPage == PageSize ? null : _grid.RowsPerPage,
                Dense = _dense,
            };
        }
    }

    protected override void OnParametersSet()
    {
        // a new filter, search or view from the page reloads the rows
        var reload = _lastFilter != Filter && _grid is not null;
        reload |= FollowBindings();
        reload |= FollowView();
        FollowPageFacets();
        if (reload)
        {
            Reload();
        }

        _lastFilter = Filter;
    }

    protected override async Task OnInitializedAsync()
    {
        // a bound search is the start; the address or the default view win over it
        (_search, _searchParam, _sortParam) = (SearchText, SearchText, Sort);
        if (UrlState && DataTableState.Decode(HttpUtility.ParseQueryString(new Uri(Nav.Uri).Query)[Key]) is { } state)
        {
            ApplyFilters(state);
        }
        else if (SavedViews && (await Views.GetAsync(EntitySet)).FirstOrDefault(v => v.IsDefault) is { } view)
        {
            _activeView = view.Name;
            ApplyFilters(view.State);
        }

        await NotifySearchAsync();
        if (_disposed)
        {
            // left the page while the views loaded: subscribing now would keep it alive (and on the assistant's surface) for good
            return;
        }

        _selection.Changed += Reload;
        if (UrlState)
        {
            Nav.LocationChanged += FollowAddress;
        }

        JoinSurface();

        if (Themes is { } themes)
        {
            themes.Changed += FollowSettings;
        }

        if (GroupScope is { } scope)
        {
            scope.Changed += Reload;
        }

        if (FilterSwitch is { } filters)
        {
            filters.Changed += FollowFilterSwitch;
            await CheckExemptionAsync();
        }

        if (Exportable && DataSource is null && Services.GetService<Pdf.PdfExports>() is { } pdf)
        {
            // warms the cache: the menu asks when it opens
            _ = pdf.GetAsync();
        }

        await LoadDocumentsAsync();

        if (Searchable && SearchFields.Count == 0 && DataSource is null && Services.GetService<Search.SearchFieldsCatalog>() is { } catalog)
        {
            _declaredSearch = await catalog.OfAsync(EntitySet);
            // rows loaded meanwhile did not search for the text of the address or view
            if (_declaredSearch.Count > 0 && !string.IsNullOrWhiteSpace(_search) && _grid is not null)
            {
                Reload();
            }
        }
    }

    // a render for the facets, chips or toolbar alone leaves the rows as they are (DataTableRowsGate)
    private void RenderOutsideRows(bool outsideOnly)
    {
        _holdRows = outsideOnly;
        StateHasChanged();
    }

    private ElementReference _main;
    private int? _shownPage;
    private GridData<T>? _shownData;

    [Inject] private IJSRuntime JS { get; set; } = null!;

    // the grid renders the new page without the table: scroll the rows' box now, it keeps its position for them
    private async Task ScrollRowsToTopAsync()
    {
        try
        {
            var module = await JS.InvokeAsync<IJSObjectReference>("import", "./_content/Coworkee.Client.Blazor/coworkee.js");
            await module.InvokeVoidAsync("scrollRowsToTop", _main);
        }
        catch (JSDisconnectedException)
        {
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        _holdRows = false;
        if (firstRender && _grid is not null)
        {
            _declaredOrder = DataGridLayout<T>.Named(_grid).Select(c => DataGridLayout<T>.Key(c)!).ToList();
            FitColumns();
            // the menus list the grid's columns, which exist only after the first render
            StateHasChanged();
            _ = InvokeAsync(CreateFromUrlAsync);
        }

        if (_pendingLayout is { } layout && _grid is not null)
        {
            _pendingLayout = null;
            await ApplyLayoutAsync(layout);
        }

        // a bound sort is the start, unless the address or a view brought one
        if (firstRender && Sort is { Count: > 0 } && _grid is { SortDefinitions.Count: 0 })
        {
            await DataGridLayout<T>.SortAsync(_grid, Sort);
        }

        await FollowPageModeAsync();
        await ObserveCardsEndAsync();
    }

    private void ApplyFilters(DataTableState state)
    {
        _search = state.Search;
        RestoreFacets(state);
        _selection.Restore(state.Facets);
        _pendingLayout = state.HasLayout || state.HiddenColumns.Count > 0 || state.ColumnFilters is { Count: > 0 } ? state : null;
    }

    private async Task ApplyLayoutAsync(DataTableState state)
    {
        var grid = _grid!;
        await DataGridLayout<T>.ApplyAsync(grid, state, _declaredOrder);
        _dense = state.Dense;
        await DataGridLayout<T>.SortAsync(grid, state.Sort ?? []);
        await grid.SetRowsPerPageAsync(state.PageSize ?? PageSize);
        await ReloadAsync();
        StateHasChanged();
    }

    // columns without a property have nothing to group by
    private void FitColumns()
    {
#pragma warning disable BL0005 // only where the page left the parameter unset
        foreach (var column in _grid!.RenderedColumns)
        {
            if (!DataGridLayout<T>.IsProperty(column))
            {
                column.Groupable ??= false;
            }

            FitFilter(column);
            FitCell(column);
        }
#pragma warning restore BL0005
    }

    private Task GroupingChangedAsync(IReadOnlyList<string> grouping)
    {
        StateHasChanged();
        return ReloadAsync();
    }

    private string ShareLink() => Nav.GetUriWithQueryParameter(Key, CurrentState.Encode());

    private void WriteUrl()
    {
        if (UrlState)
        {
            var state = CurrentState.Filters();
            var next = state.IsEmpty ? null : state.Encode();
            // nothing of ours to change: a navigation built from a not yet settled address would undo the page's own query parameters
            if (HttpUtility.ParseQueryString(new Uri(Nav.Uri).Query)[Key] != next)
            {
                _written.Add(next);
                Nav.NavigateTo(Nav.GetUriWithQueryParameter(Key, next), replace: true);
            }
        }
    }

    // a link to the open page (the assistant's, a shared one) with other filters under our key: they apply, the layout stays
    private void FollowAddress(object? sender, LocationChangedEventArgs e)
    {
        var value = HttpUtility.ParseQueryString(new Uri(e.Location).Query)[Key];
        // our own writes settle later (WebAssembly): one of them arriving after a newer change must not bring the old filters back
        var own = _written.IndexOf(value);
        if (own >= 0)
        {
            _written.RemoveRange(0, own + 1);
            return;
        }

        if (DataTableState.Decode(value) is not { } state || value == CurrentState.Filters().Encode())
        {
            return;
        }

        _ = InvokeAsync(() => ApplyStateAsync(CurrentState with { Search = state.Search, Facets = state.Facets, ColumnFilters = state.ColumnFilters, Advanced = state.Advanced }));
    }

    private bool _disposed;

    public void Dispose()
    {
        _disposed = true;
        Nav.LocationChanged -= FollowAddress;
        if (FilterSwitch is { } filters)
        {
            filters.Changed -= FollowFilterSwitch;
        }

        LeaveSurface();
        _selection.Changed -= Reload;
        DisposeCards();
        DisposeDocuments();
        _live?.Cancel();
        _facetLoad?.Cancel();
        _counting?.Cancel();
        if (Themes is { } themes)
        {
            themes.Changed -= FollowSettings;
        }

        if (GroupScope is { } scope)
        {
            scope.Changed -= Reload;
        }
    }

    public Task ReloadAsync()
    {
        _pages?.Clear();
        _recount = true;
        _facetKey = null; // rows changed, or the group selection: the counts too
        // cards load themselves: right after a switch from endless rows the hidden grid still holds the loader of the scrolling rows and would load nothing
        if (CardsShown && _grid is { } grid)
        {
            return LoadCardsAsync(grid.SortDefinitions.Values.OrderBy(s => s.Index), CancellationToken.None);
        }

        return _grid?.ReloadServerData() ?? Task.CompletedTask;
    }

    private void Reload() => InvokeAsync(() =>
    {
        WriteUrl();
        return ReloadAsync();
    });

    private async Task SelectionChangedAsync(HashSet<T> selected)
    {
        _selected = selected;
        await SelectedItemsChanged.InvokeAsync(selected);
    }

    private async Task CreateAsync() => await CreateAsync(null);

    private async Task CreateAsync(IReadOnlyDictionary<string, string>? values)
    {
        if (OnCreateWith.HasDelegate && (values is not null || !OnCreate.HasDelegate))
        {
            await OnCreateWith.InvokeAsync(values ?? new Dictionary<string, string>());
        }
        else
        {
            await OnCreate.InvokeAsync();
        }

        await ReloadAsync();
    }

    private async Task EditAsync(T item)
    {
        await OnEdit.InvokeAsync(item);
        await ReloadAsync();
    }

    private async Task DeleteAsync(IReadOnlyCollection<T> items)
    {
        var what = items.Count == 1 && DescribeItem is not null ? DescribeItem(items.First()) : L["{0} entries", items.Count];
        if (!await Dialogs.ConfirmAsync(L["Delete"], L["Delete {0}? This cannot be undone.", what], L["Delete"], L["Cancel"], Icons.Material.Outlined.DeleteForever))
        {
            return;
        }

        await OnDelete!(items);
        _selected = [];
        await ReloadAsync();
    }

    // the headers are the titles the table shows; a column without its own title keeps the field name
    private List<(string Field, string? Header)> ExportColumns() => _grid is null ? [] : DataGridLayout<T>.Named(_grid)
        .Where(c => DataGridLayout<T>.IsProperty(c) && !DataGridLayout<T>.IsHidden(c) && c.PropertyName?.Contains('.') == false)
        .Select(c => (c.PropertyName!, string.IsNullOrEmpty(c.Title) || c.Title == c.PropertyName ? (string?)null : c.Title))
        .Concat(ExtraExportColumns)
        .ToList();

    /// <summary>Mails this list as it is filtered and sorted now, on a schedule.</summary>
    private MudMenu? _exportMenu;

    private async Task ScheduleExportAsync()
    {
        // the menu item waits for its click handler before the menu closes: closed first, it does not stay open behind the dialog
        if (_exportMenu is not null)
        {
            await _exportMenu.CloseMenuAsync();
        }

        var query = ExportQueries.Of(ExportFileFormat.Xlsx, new ODataQuery { Filter = CurrentFilter, OrderBy = _orderBy }, ExportColumns());
        var api = Services.GetRequiredService<IDataTransferApi>();
        if (await Exports.ExportScheduleDialog.ShowAsync(Dialogs, L["Schedule export"], EntitySet, query, ExportFileName) is { } request)
        {
            await Snackbar.RunAsync(() => api.SaveExportScheduleAsync(null, request), L["The export is scheduled."]);
        }
    }

    private Contracts.Pdf.PdfStatusDto? _pdf;

    // PDF while the server renders it, Word and HTML with the Pdf module, each with every list template of the tenant; asked again on every open (cached until a template changes)
    private async Task ExportMenuChangedAsync(bool open)
    {
        if (open && DataSource is null && Services.GetService<Pdf.PdfExports>() is { } pdf)
        {
            _pdf = await pdf.GetAsync();
        }
    }

    private string PdfLabel(Contracts.Pdf.PdfStatusDto pdf, ExportFileFormat format, Contracts.Pdf.PdfTemplateOptionDto template) =>
        pdf.ListTemplates.Count == 1 ? Coworkee.Client.Blazor.Components.Documents.DocumentDownloadButton.FormatName(format) : $"{Coworkee.Client.Blazor.Components.Documents.DocumentDownloadButton.FormatName(format)}: {L[template.DisplayName]}";

    private Task ExportAsync(ExportFileFormat format, string? template) => ExportAsync(format switch
    {
        ExportFileFormat.Docx => ExportFormat.Word, ExportFileFormat.Html => ExportFormat.Html, _ => ExportFormat.Pdf,
    }, template);

    private async Task ExportAsync(ExportFormat format, string? template = null)
    {
        if (DataSource is null)
        {
            var fileFormat = format switch
            {
                ExportFormat.Csv => ExportFileFormat.Csv, ExportFormat.Json => ExportFileFormat.Json, ExportFormat.Pdf => ExportFileFormat.Pdf,
                ExportFormat.Word => ExportFileFormat.Docx, ExportFormat.Html => ExportFileFormat.Html, _ => ExportFileFormat.Xlsx,
            };
            var query = ExportQueries.Of(fileFormat, new ODataQuery { Filter = CurrentFilter, OrderBy = _orderBy }, ExportColumns(), ExportFileName, template);
            await ExportProgressDialog.ShowAsync(Dialogs, L["Export"], EntitySet, query, ExportFileName);
            return;
        }

        var items = await AllAsync();
        if (format == ExportFormat.Csv)
        {
            await Downloader.DownloadAsync($"{ExportFileName}.csv", "text/csv", TableExport.ToCsv(items));
        }
        else
        {
            await Downloader.DownloadAsync($"{ExportFileName}.json", "application/json", TableExport.ToJson(items));
        }
    }

    private async Task<List<T>> AllAsync()
    {
        const int Batch = 1000;
        var items = new List<T>();
        while (true)
        {
            var page = await QueryAsync(new ODataQuery { Filter = CurrentFilter, OrderBy = _orderBy, Expand = Expand, Top = Batch, Skip = items.Count, Count = false });
            items.AddRange(page.Items);
            if (page.Items.Count < Batch)
            {
                return items;
            }
        }
    }

    private Task<ODataPage<T>> QueryAsync(ODataQuery query, CancellationToken cancellationToken = default) =>
        DataSource?.QueryAsync(query, cancellationToken) ?? OData.QueryAsync<T>(EntitySet, query, cancellationToken);

    private async Task ImportAsync()
    {
        if (await Dialogs.ShowImportWizardAsync(L["Import"], EntitySet))
        {
            await ReloadAsync();
        }
    }

    private async Task SearchAsync(string? text)
    {
        _search = text;
        WriteUrl();
        await NotifySearchAsync();
        await ReloadAsync();
    }

    private async Task<GridData<T>> LoadAsync(GridState<T> state, CancellationToken cancellationToken)
    {
        try
        {
            return _shownData = await LoadRowsAsync(state, cancellationToken);
        }
        // MudDataGrid finishes setting itself up only after its first load returns, and Blazor drops a cancelled one silently: the grid would never load
        // another page. The newer load that cancelled this one brings its rows; until then the rows shown stay.
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return _shownData ?? new GridData<T> { Items = [], TotalItems = 0 };
        }
        // a refused query (a filter the server does not know) said nothing: the bar kept running over the rows of the last load
        catch (Exception exception) when (exception is ApiException or HttpRequestException)
        {
            Snackbar.Add(L["The data could not be loaded."], Severity.Error);
            return _shownData = new GridData<T> { Items = [], TotalItems = 0 };
        }
    }

    private async Task<GridData<T>> LoadRowsAsync(GridState<T> state, CancellationToken cancellationToken)
    {
        if (CardsShown)
        {
            return await LoadCardsAsync(state.SortDefinitions, cancellationToken);
        }

        if (GroupsTheResult)
        {
            return await LoadGroupsAsync(state, cancellationToken);
        }

        _orderBy = OrderBy(state.SortDefinitions);
        NotifySort();
        var filter = CurrentFilter;
        var context = Facets ? _selection.Context(BaseFilter, _facets) : null;
        // another page of the same rows: its first row shows (the rows scroll inside the table)
        var otherPage = _shownPage is { } shown && shown != state.Page;
        _shownPage = state.Page;
        var skip = state.Page * state.PageSize;
        StartRows(filter);
        var page = await QueryAsync(new ODataQuery { Filter = filter, OrderBy = _orderBy, Expand = Expand, Top = state.PageSize, Skip = skip, Count = CountWithRows }, cancellationToken);
        if (otherPage)
        {
            await ScrollRowsToTopAsync();
        }

        // a newer load (another page, filter or reload) took over: its rows are the ones to show
        cancellationToken.ThrowIfCancellationRequested();
        // after the rows: a local copy answers synchronously, counting first would keep the last page on the screen
        LoadFacets(filter, context);
        await OnLoaded.InvokeAsync(page.Items);
        Seen(filter, skip, state.PageSize, page);
        if (page.Items.Count == 0 && skip > 0 && _rowCount is { } total && _grid is { } grid)
        {
            // "next" opened the page after the last row (the rows ended right at a page): the last page, the grid would start over at the first
#pragma warning disable BL0005
            grid.CurrentPage = (int)Math.Max(0, (total - 1) / state.PageSize);
#pragma warning restore BL0005
            cancellationToken.ThrowIfCancellationRequested();
        }

        return new GridData<T> { Items = page.Items, TotalItems = GridTotal };
    }

    // grouping columns sort first, so a group stays together across pages
    private string? OrderBy(IEnumerable<SortDefinition<T>> sortDefinitions)
    {
        var sorts = sortDefinitions.ToList();
        var groups = _grid is null ? [] : DataGridLayout<T>.Grouped(_grid).Select(c => c.PropertyName!).ToList();
        var parts = groups.Select(g => sorts.FirstOrDefault(s => s.SortBy == g) is { } sort ? sort : new SortDefinition<T>(g, false, -1, _ => null))
            .Concat(sorts.Where(s => !groups.Contains(s.SortBy)))
            .Select(s => $"{s.SortBy.Replace('.', '/')} {(s.Descending ? "desc" : "asc")}")
            .ToList();
        return parts.Count == 0 ? null : string.Join(",", parts);
    }
}
