using Microsoft.AspNetCore.Components;

namespace Coworkee.Client.Blazor.Components.Data;

/// <summary>The row total below a scrolling or grouped table; it shows a new count on its own, without rendering the rows again.</summary>
public partial class DataTableTotal
{
    [Inject] private Localization.CoworkeeLocalizer L { get; set; } = null!;

    [Parameter, EditorRequired] public Func<long> Count { get; set; } = () => 0;

    /// <summary>The total is still counted: <see cref="Count"/> is the rows that arrived so far ("50+ rows").</summary>
    [Parameter] public Func<bool> Counting { get; set; } = () => false;

    private string Shown => Count().ToString("N0", System.Globalization.CultureInfo.CurrentCulture);

    internal void Refresh() => StateHasChanged();
}
