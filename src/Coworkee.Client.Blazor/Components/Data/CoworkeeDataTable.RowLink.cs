using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.Components.Data;

public partial class CoworkeeDataTable<T>
{
    /// <summary>Where a row leads: a click on the row (not on its buttons or checkbox) navigates there; the row's open link reaches it by keyboard.</summary>
    [Parameter] public Func<T, string?>? RowHref { get; set; }

    /// <summary>Called for a click on a row (not on its buttons or checkbox) and for its open button; rows with a <see cref="RowHref"/> navigate instead.</summary>
    [Parameter] public EventCallback<T> OnRowClick { get; set; }

    /// <summary>Off: no action column; rows still open by a click (<see cref="RowHref"/>, <see cref="OnRowClick"/>), edit, delete and history need their own buttons then.</summary>
    [Parameter] public bool RowActions { get; set; } = true;

    /// <summary>Extra CSS classes of a row, e.g. <c>cw-row-error</c> to highlight a failed request.</summary>
    [Parameter] public Func<T, string?>? RowClassFunc { get; set; }

    private bool RowOpens => RowHref is not null || OnRowClick.HasDelegate;

    private bool HasRowActions => RowActions && (RowOpens || OnEdit.HasDelegate || OnDelete is not null || History || HasDocuments);

    private string? RowClass(T item, int index) =>
        string.Join(' ', new[] { OnRowClick.HasDelegate || RowHref?.Invoke(item) is not null ? "cw-clickable" : null, GuideRow(item), RowClassFunc?.Invoke(item) }.OfType<string>()) is { Length: > 0 } classes
            ? classes
            : null;

    // the row's anchor for the assistant (row:<key>:<id>): its id in a class, characters outside [A-Za-z0-9_-] as "-"
    private string? GuideRow(T item) => DocumentKey(item) is { Length: > 0 } id ? "cw-guide-row-" + Coworkee.Client.Blazor.Ai.GuideKeys.ClassPart(id) : null;

    private Task RowClickedAsync(DataGridRowClickEventArgs<T> args) => OpenRowAsync(args.Item);

    private Task OpenRowAsync(T item)
    {
        if (RowHref?.Invoke(item) is { } href)
        {
            Nav.NavigateTo(href);
            return Task.CompletedTask;
        }

        return OnRowClick.InvokeAsync(item);
    }
}
