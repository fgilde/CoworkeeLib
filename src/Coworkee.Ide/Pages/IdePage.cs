using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Ide.Pages;

/// <summary>What every page of the UI has: the app, the texts, the one operation runner (buttons follow its state), dialogs and messages.</summary>
public abstract class IdePage : ComponentBase, IDisposable
{
    private bool _running;

    [Inject] protected IIdeBackend Backend { get; set; } = null!;

    [Inject] protected IdeLocalizer L { get; set; } = null!;

    [Inject] protected OperationRunner Runner { get; set; } = null!;

    [Inject] protected IdeChannel Channel { get; set; } = null!;

    [Inject] protected IDialogService Dialogs { get; set; } = null!;

    [Inject] protected ISnackbar Snackbar { get; set; } = null!;

    [Inject] protected NavigationManager Navigation { get; set; } = null!;

    /// <summary>True while an operation runs: buttons that start one are disabled.</summary>
    protected bool Busy => Runner.IsRunning;

    protected override void OnInitialized()
    {
        _running = Runner.IsRunning;
        Runner.Updated += OnRunnerUpdated;
    }

    /// <summary>Runs a CLI command through the runner; null (with a message) when another one runs.</summary>
    protected async Task<int?> RunAsync(string title, IReadOnlyList<string> command, OperationOptions? options = null)
    {
        var exitCode = await Runner.RunAsync(title, command, options);
        if (exitCode is null)
        {
            Snackbar.Add(L["Another operation is running; wait for it or cancel it."], Severity.Warning);
        }
        else if (exitCode != 0 && !Runner.Cancelled)
        {
            Snackbar.Add(L.Format("{0} failed; the output shows why.", title), Severity.Error);
        }

        return exitCode;
    }

    /// <summary>Runs a <c>--dry-run</c> and returns its lines, or null when it failed (its output stays in the log).</summary>
    protected async Task<IReadOnlyList<string>?> DryRunAsync(string title, IReadOnlyList<string> command) =>
        await RunAsync(title, command) == 0 ? Runner.Lines : null;

    /// <summary>Asks before a change; <paramref name="lines"/> is the plan (the dry run's output).</summary>
    protected Task<bool> ConfirmAsync(string title, string text, IReadOnlyList<string> lines, string confirm, bool destructive = false) =>
        Components.ConfirmDialog.AskAsync(Dialogs, title, text, lines, confirm, L["Cancel"], destructive);

    private void OnRunnerUpdated()
    {
        if (Runner.IsRunning != _running)
        {
            _running = Runner.IsRunning;
            _ = InvokeAsync(StateHasChanged);
        }
    }

    public void Dispose()
    {
        Runner.Updated -= OnRunnerUpdated;
        GC.SuppressFinalize(this);
    }
}
