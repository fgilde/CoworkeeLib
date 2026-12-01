using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Client.Blazor.Security;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using MudBlazor.Extensions;

namespace Coworkee.Client.Blazor.Components;

/// <summary>Chooses the permissions and groups an entry is visible for, in a sheet from the right; the page saves them with the rest.</summary>
public partial class VisibleForDialog
{
    private IReadOnlyList<string> _permissions = [];
    private PermissionMatch _match;
    private IEnumerable<Guid> _groups = [];

    [CascadingParameter] private IMudDialogInstance Dialog { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Parameter] public VisibleFor Current { get; set; } = new();

    /// <summary>What already limits the entry on its own, shown read-only above the choice.</summary>
    [Parameter] public string? InheritedAccess { get; set; }

    /// <summary>Names of the groups by id, so the chosen ones show by name.</summary>
    [Parameter] public IReadOnlyDictionary<Guid, string>? GroupNames { get; set; }

    protected override void OnInitialized()
    {
        _permissions = Current.Permissions ?? [];
        _match = Current.Match;
        _groups = Current.Groups ?? [];
    }

    private void Apply() => Dialog.Close(DialogResult.Ok(new VisibleFor(_permissions, _match, [.. _groups])));

    /// <summary>The chosen rule (empty when nothing is limited), or null when cancelled.</summary>
    public static async Task<VisibleFor?> EditAsync(IDialogService dialogs, string title, VisibleFor current, string? inheritedAccess, IReadOnlyDictionary<Guid, string>? groupNames = null)
    {
        var parameters = new DialogParameters { [nameof(Current)] = current, [nameof(InheritedAccess)] = inheritedAccess, [nameof(GroupNames)] = groupNames };
        var dialog = await dialogs.ShowExAsync<VisibleForDialog>(title, parameters, EditDialogExtensions.RightSheet());
        return await dialog.Result is { Canceled: false, Data: VisibleFor chosen } ? chosen : null;
    }
}
