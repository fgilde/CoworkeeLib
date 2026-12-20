using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Realtime;
using Coworkee.Contracts.Pdf;

namespace Coworkee.Client.Blazor.Pdf;

/// <summary>
/// What the export menus offer (PDF, Word, HTML with the list templates) and what the "Download as…" menus of each set offer (its document templates and
/// formats): asked once per window and asked again when an administrator changes a template (<see cref="PdfTopics.Changed"/>). Without the Pdf module
/// nothing is offered; without Gotenberg no PDF.
/// </summary>
public sealed class PdfExports(IPdfApi api, RealtimeClient realtime) : IAsyncDisposable
{
    private static readonly PdfStatusDto None = new(false, []);
    private static readonly DocumentOptionsDto NoDocuments = new([], [], 0);

    private readonly Dictionary<string, Task<DocumentOptionsDto>> _documents = new(StringComparer.OrdinalIgnoreCase);
    private Task<PdfStatusDto>? _status;
    private bool _absent;
    private IAsyncDisposable? _subscription;

    /// <summary>Raised when the templates changed; the next <see cref="GetAsync"/> asks the server again.</summary>
    public event Action? Changed;

    public async Task<PdfStatusDto> GetAsync()
    {
        try
        {
            return await (_status ??= LoadAsync());
        }
        catch (ApiException exception) when (exception.Status == 404)
        {
            // an app without the Pdf module: asked once per window, and no set has documents
            (_status, _absent) = (Task.FromResult(None), true);
            return None;
        }
        catch (Exception exception) when (exception is ApiException or HttpRequestException)
        {
            // a passing failure is asked again next time
            _status = null;
            return None;
        }
    }

    /// <summary>The document templates and formats of <paramref name="entitySet"/>; none without the module, the set's view permission or documents.</summary>
    public async Task<DocumentOptionsDto> DocumentsAsync(string entitySet)
    {
        if (!_documents.TryGetValue(entitySet, out var options))
        {
            _documents[entitySet] = options = LoadDocumentsAsync(entitySet);
        }

        try
        {
            return await options ?? NoDocuments;
        }
        catch (Exception exception) when (exception is ApiException or HttpRequestException)
        {
            _documents.Remove(entitySet);
            return NoDocuments;
        }
    }

    private async Task<DocumentOptionsDto> LoadDocumentsAsync(string entitySet)
    {
        await GetAsync();
        return _absent ? NoDocuments : await api.GetDocumentOptionsAsync(entitySet);
    }

    private async Task<PdfStatusDto> LoadAsync()
    {
        await FollowAsync();
        return await api.GetStatusAsync();
    }

    private async Task FollowAsync()
    {
        try
        {
            _subscription ??= await realtime.SubscribeAsync(PdfTopics.Changed, _ =>
            {
                _status = null;
                _documents.Clear();
                Changed?.Invoke();
                return Task.CompletedTask;
            });
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // without the hub the choices stay as they are until the next window
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_subscription is not null)
        {
            await _subscription.DisposeAsync();
        }
    }
}
