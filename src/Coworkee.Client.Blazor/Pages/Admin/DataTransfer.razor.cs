using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Components.Data.Import;
using Coworkee.Client.Blazor.Components.Exports;
using Coworkee.Client.Blazor.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Data;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.Pages.Admin;

/// <summary>
/// Every set the user may export, grouped (library sets under System, app sets under their navigation group), with import where the user may import,
/// an export dialog (format, columns, file name, schedule) and a link to the set's list; below, the user's jobs, kept live.
/// </summary>
public partial class DataTransfer : IDisposable
{
    private List<SetTile> _tiles = [];
    private List<DataTransferJobDto> _jobs = [];
    private bool _busy = true;
    private bool _loading = true;
    private string? _search;

    [Inject] private IDataTransferApi Api { get; set; } = null!;

    [Inject] private DataTransferWatcher Watcher { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private IEnumerable<INavigationContributor> Contributors { get; set; } = null!;

    [Inject] private Navigation.CoworkeePages Links { get; set; } = null!;

    // System first, then the app's groups alphabetically; the tiles of a group alphabetically
    private IEnumerable<IGrouping<string, SetTile>> Groups =>
        _tiles.Where(t => string.IsNullOrWhiteSpace(_search) || t.Title.Contains(_search.Trim(), StringComparison.CurrentCultureIgnoreCase)
                          || t.Set.EntitySet.Contains(_search.Trim(), StringComparison.OrdinalIgnoreCase))
            .OrderBy(t => !t.Set.System).ThenBy(t => t.Group, StringComparer.CurrentCulture).ThenBy(t => t.Title, StringComparer.CurrentCulture)
            .GroupBy(t => t.Group);

    public void Dispose() => Watcher.Changed -= OnChanged;

    protected override async Task OnInitializedAsync()
    {
        Watcher.Changed += OnChanged;
        await Snackbar.RunAsync(async () => _tiles = Tiles(await Api.GetSetsAsync()));
        _loading = false;
        await LoadAsync();
        await Watcher.StartAsync();
    }

    private List<SetTile> Tiles(IReadOnlyList<DataTransferSetDto> sets)
    {
        var items = Contributors.SelectMany(c => c.Items).Where(i => !i.ForceLoad).ToList();
        return
        [
            .. sets.Select(set =>
            {
                var nav = NavItemOf(set.EntitySet, items);
                var group = set.System ? L["System"] : nav?.Group is { Length: > 0 } navGroup ? L[navGroup.Split('/')[^1]] : L["App data"];
                return new SetTile(set, L[nav?.Title ?? EnumLabels.Humanize(set.EntitySet)], nav?.Icon ?? Icons.Material.Outlined.TableChart,
                    nav is null ? null : Links.Href(nav.Href), group);
            }),
        ];
    }

    /// <summary>The navigation entry of a set's list: titled like the set, or its address ends in the set's name ("ApiKeys": /admin/api-keys).</summary>
    // ponytail: a naming match; a set whose list is named otherwise gets no link and the table icon
    internal static CoworkeeNavItem? NavItemOf(string entitySet, IReadOnlyList<CoworkeeNavItem> items)
    {
        var kebab = string.Concat(entitySet.Select((c, i) => i > 0 && char.IsUpper(c) ? "-" + char.ToLowerInvariant(c) : char.ToLowerInvariant(c).ToString()));
        return items.FirstOrDefault(i => string.Equals(i.Title, entitySet, StringComparison.OrdinalIgnoreCase))
               ?? items.FirstOrDefault(i => i.Href.TrimEnd('/').Split('/')[^1] is var last
                                            && (string.Equals(last, kebab, StringComparison.OrdinalIgnoreCase) || string.Equals(last, entitySet, StringComparison.OrdinalIgnoreCase)));
    }

    private static Color StatusColor(DataTransferStatus status) => status switch
    {
        DataTransferStatus.Completed => Color.Success,
        DataTransferStatus.Failed => Color.Error,
        DataTransferStatus.Undone => Color.Warning,
        _ => Color.Info,
    };

    private async Task ImportAsync(SetTile tile)
    {
        await Dialogs.ShowImportWizardAsync(L["Import"], tile.Set.EntitySet);
        await LoadAsync();
    }

    private async Task ExportAsync(SetTile tile)
    {
        if (await ExportSetDialog.ShowAsync(Dialogs, L["Export {0}", tile.Title], tile.Set.EntitySet, tile.Title, tile.Set.Fields) is not { } choice)
        {
            return;
        }

        if (!choice.Schedule)
        {
            await ExportProgressDialog.ShowAsync(Dialogs, L["Export"], tile.Set.EntitySet, choice.Query, choice.FileName ?? tile.Title);
            await LoadAsync();
        }
        else if (await ExportScheduleDialog.ShowAsync(Dialogs, L["Schedule export"], tile.Set.EntitySet, choice.Query, tile.Title) is { } request)
        {
            await Snackbar.RunAsync(() => Api.SaveExportScheduleAsync(null, request), L["The export is scheduled."]);
        }
    }

    private async Task UndoAsync(DataTransferJobDto job)
    {
        if (await Dialogs.ConfirmAsync(L["Undo import"], L["Delete the {0} rows this import created? Updated rows keep their new values.", job.Created], L["Undo import"], L["Cancel"],
                Icons.Material.Outlined.Undo))
        {
            await Snackbar.RunAsync(() => Api.UndoAsync(job.Id));
            await LoadAsync();
        }
    }

    private async Task LoadAsync()
    {
        _busy = true;
        await Snackbar.RunAsync(async () => _jobs = [.. await Api.GetJobsAsync()]);
        _busy = false;
    }

    internal sealed record SetTile(DataTransferSetDto Set, string Title, string Icon, string? Href, string Group);

    private void OnChanged(DataTransferJobDto job) => _ = InvokeAsync(() =>
    {
        var index = _jobs.FindIndex(j => j.Id == job.Id);
        if (index < 0)
        {
            _jobs.Insert(0, job);
        }
        else
        {
            _jobs[index] = job;
        }

        _jobs = [.. _jobs];
        StateHasChanged();
    });
}
