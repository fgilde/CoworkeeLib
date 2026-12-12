using Coworkee.Client.Blazor.Data;
using Coworkee.Contracts.Data;

namespace Coworkee.Client.Blazor.Components.Data;

// The total never holds the rows back: pages are asked for without $count. A page that ends before its size tells the total; otherwise one count of
// its own runs in the background, and until it arrives the pager says "of many" and lets the next page open. A newer filter ends an older count;
// a reload counts again and keeps showing the old total meanwhile. Sorting and paging keep the count of their filter.
public partial class CoworkeeDataTable<T>
{
    private string? _countFilter;
    private bool _recount;
    private bool _rowsFresh;
    private bool _keepCount;
    private bool _counted;
    private long? _rowCount = 0;
    private long _rowsSeen;
    private CancellationTokenSource? _counting;
    private DataTablePager<T>? _pager;

    // a local copy counts as cheaply as it finds the rows: it counts with them, as before
    private bool CountWithRows => DataSource is null && Services.GetService(typeof(IClientDataCache)) is IClientDataCache cache && cache.AnswersLocally(EntitySet);

    // what the grid pages through: the total, or the rows seen and one more, so the next page opens
    private int GridTotal => (int)(_rowCount ?? _rowsSeen + 1);

    // the rows of this filter load: a new filter (or a reload) counts again once its first page is there
    private void StartRows(string? filter)
    {
        if (filter == _countFilter && !_recount)
        {
            return;
        }

        _counting?.Cancel();
        _counting = null;
        _keepCount = filter == _countFilter;
        (_countFilter, _recount, _rowsFresh, _counted) = (filter, false, true, false);
    }

    // a page of the filter arrived: it may tell the total, else the count starts
    private void Seen(string? filter, int skip, int top, ODataPage<T> page)
    {
        if (filter != _countFilter)
        {
            return;
        }

        if (_rowsFresh)
        {
            // until the first page the previous total stays on screen; a reload keeps it until its count arrives
            (_rowsFresh, _rowsSeen) = (false, 0);
            _rowCount = _keepCount ? _rowCount : null;
        }

        var end = skip + page.Items.Count;
        // a short page ends the rows; an empty one after the rows seen ends them at its start
        var ended = page.Items.Count < top && (page.Items.Count > 0 || skip == 0 || _rowsSeen >= skip);
        _rowsSeen = Math.Max(_rowsSeen, end);
        // a local copy (or a data source) counts with the rows anyway
        if ((page.Count ?? (ended ? end : null)) is { } total)
        {
            Known(total);
            return;
        }

        // more rows than the count said: it is out of date
        if (_rowCount < end)
        {
            (_rowCount, _counted) = (null, false);
        }

        if (!_counted && _counting is null)
        {
            _ = CountInBackgroundAsync(filter);
        }
    }

    private void Known(long total)
    {
        _counting?.Cancel();
        (_counting, _rowCount, _counted) = (null, total, true);
        Counted(total);
        CountArrived();
    }

    private async Task CountInBackgroundAsync(string? filter)
    {
        var counting = _counting = new CancellationTokenSource();
        try
        {
            // the rows return first, also where a local copy answers at once
            await Task.Yield();
            var page = await QueryAsync(new ODataQuery { Filter = filter, Expand = Expand, Top = 0, Count = true }, counting.Token);
            if (counting != _counting || counting.IsCancellationRequested || page.Count is not { } total)
            {
                return;
            }

            Known(total);
            ShowCount();
        }
        catch (Exception exception) when (exception is OperationCanceledException or Api.ApiException or HttpRequestException)
        {
            // the pager keeps "of many"; the next page asks again
            if (counting == _counting)
            {
                _counting = null;
            }
        }
    }

    // the count arrived after the rows: the pager or the total below the rows show it, the rows stay
    private void ShowCount()
    {
        if (CardsShown)
        {
            // "Load more" below the cards follows the total
            StateHasChanged();
            return;
        }

        if (Endless)
        {
            _total?.Refresh();
            // the scrolling rows learn their new length from the kept pages, without a request
            _ = _grid?.ReloadServerData();
            return;
        }

        // grouped or as cards the grid shows something else
        if (!GroupsTheResult && !CardsShown && _shownData is { } shown)
        {
            shown.TotalItems = GridTotal;
            // rows went away while the old total showed: the page after the last row goes back to the last page
            if (_grid is { CurrentPage: > 0 } grid && grid.CurrentPage * grid.RowsPerPage >= GridTotal)
            {
                grid.NavigateTo(MudBlazor.Page.Last);
            }
        }

        _pager?.Refresh();
        _grid?.PagerStateHasChangedEvent?.Invoke();
    }
}
