using Microsoft.AspNetCore.Components;

namespace Coworkee.Ide.Components;

/// <summary>The output of the running or last operation: its lines as they come, its state, Cancel, and the files it changed as links into the IDE.</summary>
public partial class LogPanel : IDisposable
{
    private int _pending;
    private bool _collapsed;
    private bool _wasRunning;

    [Parameter, EditorRequired] public OperationRunner Runner { get; set; } = null!;

    [Inject] private IdeChannel Channel { get; set; } = null!;

    [Inject] private IIdeBackend Backend { get; set; } = null!;

    [Inject] private IdeLocalizer L { get; set; } = null!;

    protected override void OnInitialized() => Runner.Updated += OnUpdated;

    // at most ten renders a second, however fast the lines come
    private void OnUpdated()
    {
        if (Interlocked.Exchange(ref _pending, 1) == 0)
        {
            _ = RenderSoonAsync();
        }
    }

    private async Task RenderSoonAsync()
    {
        await Task.Delay(100);
        Interlocked.Exchange(ref _pending, 0);
        await InvokeAsync(() =>
        {
            // a new run opens the panel again
            if (Runner.IsRunning && !_wasRunning)
            {
                _collapsed = false;
            }

            _wasRunning = Runner.IsRunning;
            StateHasChanged();
        });
    }

    private string Relative(string path) => Path.GetRelativePath(Backend.Root, path).Replace('\\', '/');

    private void Open(string path) => Channel.Send(IdeMessages.Open(path, null));

    public void Dispose()
    {
        Runner.Updated -= OnUpdated;
        GC.SuppressFinalize(this);
    }
}
