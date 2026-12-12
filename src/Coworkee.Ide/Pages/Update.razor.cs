namespace Coworkee.Ide.Pages;

/// <summary><c>coworkee update</c>: the dry run first (breaking changes, rule changes, manual steps), then the update on a click.</summary>
public partial class Update
{
    private string? _version;
    private string? _latest;
    private IReadOnlyList<string>? _plan;
    private bool _failed;
    private bool _updated;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        _version = Backend.CoworkeeVersion();
    }

    protected override async Task OnInitializedAsync()
    {
        var preview = PreviewAsync();
        _latest = await Backend.LatestCoworkeeVersionAsync(CancellationToken.None);
        await preview;
    }

    private async Task PreviewAsync()
    {
        _failed = false;
        var lines = await DryRunAsync(L["Update preview"], Backend.Cli("update", "--dry-run"));
        (_plan, _failed) = (lines, lines is null && !Runner.Cancelled);
    }

    private async Task UpdateAsync()
    {
        if (await RunAsync(L["Update"], Backend.Cli("update"), new OperationOptions(TrackChanges: true)) != 0)
        {
            return;
        }

        _updated = true;
        _version = Backend.CoworkeeVersion();
        _plan = null;
        Channel.Send(IdeMessages.Version(_version, _latest));
    }

    // "Breaking changes in 0.1.40:", "Manual steps:"
    private static bool IsHeading(string line) => line.EndsWith(':') && !line.StartsWith(' ');
}
