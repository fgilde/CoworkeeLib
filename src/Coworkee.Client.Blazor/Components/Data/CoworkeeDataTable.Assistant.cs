using Coworkee.Client.Blazor.Ai;
using Coworkee.Client.Blazor.Data;
using Coworkee.Contracts.Data;

namespace Coworkee.Client.Blazor.Components.Data;

// the table as the assistant sees it (read_page, set_table_state): registered in AssistantSurface while it is on the page
public partial class CoworkeeDataTable<T> : IAssistantTable
{
    private IDisposable? _onSurface;
    private TaskCompletionSource? _countWaiter;

    string IAssistantTable.EntitySet => EntitySet;

    string IAssistantTable.Key => Key;

    DataTableState IAssistantTable.State => CurrentState;

    long IAssistantTable.Total => _count;

    int IAssistantTable.Selected => _selected.Count;

    IReadOnlyList<FacetGroupDto> IAssistantTable.Facets => _facets;

    IReadOnlyList<DataTableColumn> IAssistantTable.Columns => LayoutColumns;

    async Task<long> IAssistantTable.ApplyAsync(DataTableState state)
    {
        // the assistant's window may call from outside the table's render cycle
        await InvokeAsync(() => ApplyStateAsync(state));
        if (_grid is not null && !_counted)
        {
            // the rows are there; their count runs in the background
            var waiter = _countWaiter = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            await Task.WhenAny(waiter.Task, Task.Delay(TimeSpan.FromSeconds(5)));
        }

        return _count;
    }

    Task IAssistantTable.SetColumnsAsync(IReadOnlyList<string> visible) => InvokeAsync(() => SetColumnsAsync(visible));

    Task<AssistantCreateStatus> IAssistantTable.OpenCreateAsync(IReadOnlyDictionary<string, string>? values) => OpenCreateAsync(values);

    private void JoinSurface() => _onSurface = Services.GetService(typeof(AssistantSurface)) is AssistantSurface surface ? surface.Register(this) : null;

    private void LeaveSurface() => _onSurface?.Dispose();

    private void CountArrived()
    {
        _countWaiter?.TrySetResult();
        _countWaiter = null;
    }
}
