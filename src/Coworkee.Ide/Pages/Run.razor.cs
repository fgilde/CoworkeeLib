using Coworkee.Cli.Spec;
using Microsoft.AspNetCore.Components;

namespace Coworkee.Ide.Pages;

/// <summary>coworkee run: start and stop the app, its addresses and dashboard link, its output; the doctor next to it.</summary>
public partial class Run
{
    private int _pending;

    [Inject] private AppRunner App { get; set; } = null!;

    // before the first start: the addresses of the launch settings
    private IReadOnlyList<AppEndpoint> Endpoints => App.Endpoints.Count > 0 ? App.Endpoints : AspireOutput.Endpoints(Backend.Root);

    protected override void OnInitialized()
    {
        base.OnInitialized();
        App.Updated += OnUpdated;
    }

    // the app keeps running when the page is left; StartAsync ends with it
    private void Start() => _ = App.StartAsync();

    private Task DoctorAsync() => RunAsync(L["Check the tools"], Backend.Cli("doctor"));

    // the app host writes many lines: at most ten renders a second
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
        await InvokeAsync(StateHasChanged);
    }

    protected override void OnClosed() => App.Updated -= OnUpdated;
}
