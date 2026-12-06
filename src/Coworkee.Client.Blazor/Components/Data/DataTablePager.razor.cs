using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.Components.Data;

/// <summary>
/// The table's pager: MudBlazor's page size and range, with navigation of its own so the last-page button can be off (disabled, also for the keyboard)
/// while the total is still counted; meanwhile the range reads "1-25 of many".
/// </summary>
public partial class DataTablePager<T> : IDisposable
{
    [Inject] private Localization.CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private ILocalizationInterceptor MudTexts { get; set; } = null!;

    // MudBlazor's own pager texts, as its pager reads them (translated through CoworkeeMudLocalization)
    private string Mud(string key) => MudTexts.Handle(key);

    [CascadingParameter] public MudDataGrid<T>? DataGrid { get; set; }

    [Parameter, EditorRequired] public Func<bool> Counting { get; set; } = () => false;

    private bool BackDisabled => DataGrid is not { CurrentPage: > 0 };

    private bool ForwardDisabled => DataGrid is not { } grid || (grid.CurrentPage + 1) * grid.RowsPerPage >= grid.GetFilteredItemsCount();

    protected override void OnInitialized()
    {
        if (DataGrid is not null)
        {
            DataGrid.PagerStateHasChangedEvent += Changed;
        }
    }

    // the count arrived: the pager shows it without the table (and its rows) rendering
    internal void Refresh() => StateHasChanged();

    private void Changed() => InvokeAsync(StateHasChanged);

    public void Dispose()
    {
        if (DataGrid is not null)
        {
            DataGrid.PagerStateHasChangedEvent -= Changed;
        }
    }
}
