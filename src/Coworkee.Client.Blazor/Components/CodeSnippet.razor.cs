using Coworkee.Client.Blazor.Localization;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using MudBlazor;

namespace Coworkee.Client.Blazor.Components;

/// <summary>Code or a command to take along: shown monospaced (scrolling sideways when long), with a button that copies it.</summary>
public partial class CodeSnippet
{
    [Inject] private IJSRuntime JS { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Parameter, EditorRequired] public string Text { get; set; } = string.Empty;

    /// <summary>A caption above the code, e.g. "Install".</summary>
    [Parameter] public string? Label { get; set; }

    [Parameter] public string? TestId { get; set; }

    private async Task CopyAsync()
    {
        try
        {
            await JS.InvokeVoidAsync("navigator.clipboard.writeText", Text);
            Snackbar.Add(L["Copied"], Severity.Success);
        }
        catch (JSException)
        {
            // ponytail: no clipboard (insecure origin, denied permission) - the code stays selectable
        }
    }
}
