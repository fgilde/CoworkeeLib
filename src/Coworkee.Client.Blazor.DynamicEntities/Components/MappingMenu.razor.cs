using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.DynamicEntities;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.DynamicEntities.Components;

/// <summary>
/// "View as" and "Transfer to" for the mappings of a set the user may read: on a list for the records he sees (up to the server's limits), on a
/// record's page for that record. Hidden while the set has no mapping; follows changes of the mappings.
/// </summary>
public partial class MappingMenu
{
    private IReadOnlyList<DynamicMappingDto>? _mappings;
    private string? _loadedFor;

    [Inject] private Api.IDynamicEntitiesApi Api { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Parameter, EditorRequired] public string Set { get; set; } = null!;

    /// <summary>The records the menu acts on; null: those of the list.</summary>
    [Parameter] public IReadOnlyList<Guid>? Ids { get; set; }

    [Parameter] public string? Class { get; set; }

    // a page renders it again with new ids each time; the mappings are those of the set
    protected override Task OnParametersSetAsync() => _loadedFor == Set ? Task.CompletedTask : LoadAsync();

    private async Task LoadAsync()
    {
        _loadedFor = Set;
        try
        {
            _mappings = await Api.GetMappingsAsync(Set);
        }
        catch (ApiException)
        {
            // an app without mappings, or a server of an older version: no menu
            _mappings = [];
        }
    }

    private Task ViewAsync(DynamicMappingDto mapping) => MappingViewDialog.ShowAsync(Dialogs, L, mapping, Ids);

    private async Task TransferAsync(DynamicMappingDto mapping)
    {
        var what = Ids is { Count: 1 } ? L["The record becomes a new record of {0}.", mapping.TargetSet] : L["Every record of the list becomes a new record of {0}.", mapping.TargetSet];
        if (!await Dialogs.ConfirmAsync(L["Transfer to: {0}", L[mapping.Title]], what, L["Transfer"], L["Cancel"], Icons.Material.Outlined.DriveFileMove))
        {
            return;
        }

        await Snackbar.RunAsync(async () =>
        {
            var job = await Api.TransferMappingAsync(mapping.Id, Ids);
            Snackbar.Add(L["The transfer of {0} records runs as an import; its progress shows under Import and export.", job.Total], Severity.Info);
        });
    }
}
