using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Localization;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.Components.Users;

/// <summary>Checks several users to add them in one go, e.g. to a group or a role; <see cref="Filter"/> leaves out those who are in already.</summary>
public partial class AddUsersDialog
{
    private IReadOnlyList<Guid> _ids = [];

    [CascadingParameter] private IMudDialogInstance Dialog { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    /// <summary>OData filter of the users offered, e.g. <c>not Groups/any(m: m/GroupId eq …)</c>.</summary>
    [Parameter] public string? Filter { get; set; }

    /// <summary>The users checked, empty when cancelled.</summary>
    public static async Task<IReadOnlyList<Guid>> PickAsync(IDialogService dialogs, string title, string? filter)
    {
        var dialog = await dialogs.ShowSideSheetAsync<AddUsersDialog>(title, new DialogParameters { [nameof(Filter)] = filter });
        return await dialog.Result is { Canceled: false, Data: IReadOnlyList<Guid> ids } ? ids : [];
    }
}
