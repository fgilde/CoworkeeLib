using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Ide.Components;

/// <summary>Asks before a change and shows its plan (the dry run's lines, what was not changed as warnings).</summary>
public partial class ConfirmDialog
{
    [CascadingParameter] private IMudDialogInstance Dialog { get; set; } = null!;

    [Parameter] public string Title { get; set; } = string.Empty;

    [Parameter] public string Text { get; set; } = string.Empty;

    [Parameter] public IReadOnlyList<string> Lines { get; set; } = [];

    [Parameter] public string ConfirmText { get; set; } = "OK";

    [Parameter] public string CancelText { get; set; } = "Cancel";

    [Parameter] public bool Destructive { get; set; }

    public static async Task<bool> AskAsync(IDialogService dialogs, string title, string text, IReadOnlyList<string> lines, string confirm, string cancel, bool destructive)
    {
        var parameters = new DialogParameters<ConfirmDialog>
        {
            { d => d.Title, title },
            { d => d.Text, text },
            { d => d.Lines, lines },
            { d => d.ConfirmText, confirm },
            { d => d.CancelText, cancel },
            { d => d.Destructive, destructive },
        };
        var dialog = await dialogs.ShowAsync<ConfirmDialog>(title, parameters, new DialogOptions { MaxWidth = MaxWidth.Medium, FullWidth = true, CloseOnEscapeKey = true, CloseButton = false });
        var result = await dialog.Result;
        return result is { Canceled: false };
    }

    private void Confirm() => Dialog.Close(DialogResult.Ok(true));

    private void Cancel() => Dialog.Cancel();
}
