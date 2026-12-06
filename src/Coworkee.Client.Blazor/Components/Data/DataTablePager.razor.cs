using Microsoft.AspNetCore.Components;

namespace Coworkee.Client.Blazor.Components.Data;

/// <summary>The table's pager: while the total is still counted it shows the rows as "1-25 of many" and keeps the last-page button off.</summary>
public partial class DataTablePager<T>
{
    [Inject] private Localization.CoworkeeLocalizer L { get; set; } = null!;

    [Parameter, EditorRequired] public Func<bool> Counting { get; set; } = () => false;

    // the count arrived: the pager shows it without the table (and its rows) rendering
    internal void Refresh() => StateHasChanged();
}
