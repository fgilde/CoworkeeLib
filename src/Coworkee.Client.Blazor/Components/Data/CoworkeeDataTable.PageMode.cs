using Coworkee.Client.Blazor.Data;
using Coworkee.Contracts.Settings;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.Components.Data;

public partial class CoworkeeDataTable<T>
{
    private DataTablePages<T>? _pages;
    private bool? _wasEndless;
    private bool _modeSwitched;

    /// <summary>Pager or endless scrolling; by default the setting <c>DataTable.DefaultPageMode</c>.</summary>
    [Parameter] public DataTablePageMode PageMode { get; set; }

    /// <summary>Height of the scrolling rows in endless mode, any CSS length.</summary>
    [Parameter] public string EndlessHeight { get; set; } = "calc(100vh - 300px)";

    /// <summary>
    /// The rows scroll inside the table, at most <see cref="Height"/> high, so the column headers, the horizontal scrollbar and the pager or total stay in
    /// view; on narrow screens the page scrolls. Off, the page scrolls the whole table (endless scrolling keeps its own height).
    /// </summary>
    [Parameter] public bool FillHeight { get; set; } = true;

    /// <summary>The height of the scrolling rows, any CSS length; by default <see cref="EndlessHeight"/>.</summary>
    [Parameter] public string? Height { get; set; }

    internal string ScrollHeight => Height ?? EndlessHeight;

    private bool Fills => FillHeight && !Endless;

    private string GridClass => $"{(GroupsTheResult ? "cw-grouped-result " : null)}{(Fills ? "cw-table-fill " : null)}{(CardsShown ? "cw-table-hidden" : null)}".Trim();

    private string? GridStyle => Fills ? $"--cw-table-height:{ScrollHeight}" : null;

    private Theming.ThemeService? Themes => Services.GetService(typeof(Theming.ThemeService)) as Theming.ThemeService;

    private DataTablePageMode ResolvedPageMode => PageMode != DataTablePageMode.FromSettings ? PageMode
        : Enum.TryParse<DataTablePageMode>(Themes?.ClientSettings.GetValueOrDefault(TableSettings.DefaultPageMode), true, out var mode) && mode != DataTablePageMode.FromSettings
            ? mode : DataTablePageMode.Pager;

    private bool IsGrouped => _grid is not null && DataGridLayout<T>.Grouped(_grid).Any();

    // MudDataGrid cannot virtualize groups: grouped, the grid has pages (the groups of the whole result scroll inside each group); a grouping still to be
    // restored counts already, so the grid does not start scrolling and load rows the groups hide
    private bool Endless => !CardsShown && ResolvedPageMode == DataTablePageMode.EndlessScroll && !IsGrouped && _pendingLayout?.GroupBy is not { Count: > 0 };

    // only where the grid groups the loaded page (a data source, a client that cannot group): groups of the whole result scroll inside each group
    private bool GroupedInPages => ResolvedPageMode == DataTablePageMode.EndlessScroll && IsGrouped && !GroupsTheResult;

    // a changed PageSize starts over with pages of the new size
    private DataTablePages<T> Pages => _pages is { } pages && pages.Size == Math.Max(PageSize, 50) ? pages : _pages = new DataTablePages<T>(Math.Max(PageSize, 50));

    private Func<GridState<T>, CancellationToken, Task<GridData<T>>>? PagedLoader => Endless ? null : LoadAsync;

    private Func<GridStateVirtualize<T>, CancellationToken, Task<GridData<T>>>? EndlessLoader => Endless ? LoadEndlessAsync : null;

    private float RowHeight => Dense ? 37 : 53;

    private void FollowSettings() => InvokeAsync(StateHasChanged);

    // switching between pages and scrolling (setting, grouping) loads the rows the new way, after the render that gave the grid its new loaders
    private async Task FollowPageModeAsync()
    {
        if (_grid is null)
        {
            return;
        }

        if (_modeSwitched)
        {
            _modeSwitched = false;
            await ReloadAsync();
            return;
        }

        if (_wasEndless == Endless)
        {
            return;
        }

        var switched = _wasEndless is not null;
        _wasEndless = Endless;
        // the cards loaded themselves when they were switched on (FollowView)
        if (switched && !CardsShown)
        {
            _modeSwitched = true;
            StateHasChanged();
        }
    }

    private async Task<GridData<T>> LoadEndlessAsync(GridStateVirtualize<T> state, CancellationToken cancellationToken)
    {
        _orderBy = OrderBy(state.SortDefinitions);
        NotifySort();
        var filter = CurrentFilter;
        var context = Facets ? _selection.Context(BaseFilter, _facets) : null;
        var key = string.Join('\n', filter, _orderBy, Expand, System.Text.Json.JsonSerializer.Serialize(context));
        var fresh = false;
        var pages = Pages;
        StartRows(filter);
        LoadFacets(filter, context);
        // the grid cancels this call when it scrolls on; the page goes on loading (DataTablePages) and only a new query ends it
        var orderBy = _orderBy;
        var items = await pages.GetAsync(key, state.StartIndex, state.Count, async (skip, top, first, loadCancellation) =>
        {
            fresh |= first;
            // the total comes on its own (Seen), the rows do not wait for it
            var page = await QueryAsync(new ODataQuery { Filter = filter, OrderBy = orderBy, Expand = Expand, Top = top, Skip = skip, Count = CountWithRows }, loadCancellation);
            await OnLoaded.InvokeAsync(page.Items);
            Seen(filter, skip, top, page);
            return page;
        }, cancellationToken);
        if (fresh)
        {
            // the total below the rows; the rows render when the grid gets them
            _total?.Refresh();
        }

        // until the count arrives the rows grow by the pages that came: scrolling to the end loads the next one
        return new GridData<T> { Items = items, TotalItems = GridTotal };
    }
}
