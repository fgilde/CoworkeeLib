using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Realtime;
using Coworkee.Contracts.Pdf;

namespace Coworkee.Client.Blazor.Pdf;

/// <summary>
/// Whether the export menus offer PDF and with which list templates: asked once per window and asked again when an administrator changes a template
/// (<see cref="PdfTopics.Changed"/>). Without the Pdf module, or while Gotenberg is not configured, nothing is offered.
/// </summary>
public sealed class PdfExports(IPdfApi api, RealtimeClient realtime) : IAsyncDisposable
{
    private static readonly PdfStatusDto None = new(false, []);

    private Task<PdfStatusDto>? _status;
    private IAsyncDisposable? _subscription;

    /// <summary>Raised when the templates changed; the next <see cref="GetAsync"/> asks the server again.</summary>
    public event Action? Changed;

    public async Task<PdfStatusDto> GetAsync()
    {
        try
        {
            return await (_status ??= LoadAsync());
        }
        catch (Exception exception) when (exception is ApiException or HttpRequestException)
        {
            // an app without the Pdf module answers 404: no PDF; a passing failure is asked again next time
            _status = null;
            return None;
        }
    }

    private async Task<PdfStatusDto> LoadAsync()
    {
        try
        {
            _subscription ??= await realtime.SubscribeAsync(PdfTopics.Changed, _ =>
            {
                _status = null;
                Changed?.Invoke();
                return Task.CompletedTask;
            });
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // without the hub the choices stay as they are until the next window
        }

        return await api.GetStatusAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (_subscription is not null)
        {
            await _subscription.DisposeAsync();
        }
    }
}
