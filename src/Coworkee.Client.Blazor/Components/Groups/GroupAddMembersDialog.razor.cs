using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Localization;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.Components.Groups;

/// <summary>Checks several users who are not members of a group yet, to add them in one go.</summary>
public partial class GroupAddMembersDialog
{
    private IReadOnlyList<Guid> _ids = [];

    [CascadingParameter] private IMudDialogInstance Dialog { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Parameter] public Guid GroupId { get; set; }

    // members are not offered again
    private string Filter => $"not Groups/any(m: m/GroupId eq {GroupId})";

    /// <summary>The users checked, empty when cancelled.</summary>
    public static async Task<IReadOnlyList<Guid>> PickAsync(IDialogService dialogs, string title, Guid groupId)
    {
        var dialog = await dialogs.ShowSideSheetAsync<GroupAddMembersDialog>(title, new DialogParameters { [nameof(GroupId)] = groupId });
        return await dialog.Result is { Canceled: false, Data: IReadOnlyList<Guid> ids } ? ids : [];
    }
}
