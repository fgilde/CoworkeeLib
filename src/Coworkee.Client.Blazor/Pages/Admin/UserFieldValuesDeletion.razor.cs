using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Localization;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using MudBlazor.Extensions;

namespace Coworkee.Client.Blazor.Pages.Admin;

/// <summary>Asks before the values of a deleted user field go: the administrator types its key.</summary>
public partial class UserFieldValuesDeletion
{
    private string? _typed;

    [CascadingParameter] private IMudDialogInstance Dialog { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Parameter, EditorRequired] public string Key { get; set; } = string.Empty;

    [Parameter, EditorRequired] public string Label { get; set; } = string.Empty;

    public static async Task<bool> ConfirmAsync(IDialogService dialogs, CoworkeeLocalizer l, string key, string label)
    {
        var parameters = new DialogParameters { [nameof(Key)] = key, [nameof(Label)] = label };
        var dialog = await dialogs.ShowExAsync<UserFieldValuesDeletion>(l["Delete stored values"], parameters, EditDialogExtensions.Small());
        return await dialog.Result is { Canceled: false };
    }
}
