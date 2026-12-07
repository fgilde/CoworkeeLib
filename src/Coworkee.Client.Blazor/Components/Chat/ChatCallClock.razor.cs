using Coworkee.Client.Blazor.Chat;
using Microsoft.AspNetCore.Components;

namespace Coworkee.Client.Blazor.Components.Chat;

/// <summary>The time since <see cref="Since"/> as <c>m:ss</c>, ticking every second.</summary>
public partial class ChatCallClock : IDisposable
{
    private readonly CancellationTokenSource _stop = new();

    [Parameter] public DateTimeOffset? Since { get; set; }

    protected override void OnInitialized() => _ = TickAsync();

    public void Dispose() => _stop.Cancel();

    private static TimeSpan Elapsed(TimeSpan span) => span < TimeSpan.Zero ? TimeSpan.Zero : TimeSpan.FromSeconds(Math.Floor(span.TotalSeconds));

    private async Task TickAsync()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        try
        {
            while (await timer.WaitForNextTickAsync(_stop.Token))
            {
                await InvokeAsync(StateHasChanged);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }
}
