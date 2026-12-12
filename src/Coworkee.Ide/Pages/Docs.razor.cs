namespace Coworkee.Ide.Pages;

/// <summary>Search in the Coworkee documentation; offline the pages whose title matches. The results open in the browser.</summary>
public partial class Docs
{
    private string? _query;
    private IReadOnlyList<DocsHit>? _hits;
    private bool _searching;
    private CancellationTokenSource? _search;

    private async Task SearchAsync(string? query)
    {
        _query = query;
        _search?.Cancel();
        if (string.IsNullOrWhiteSpace(query))
        {
            (_hits, _searching) = (null, false);
            return;
        }

        using var search = _search = CancellationTokenSource.CreateLinkedTokenSource(PageClosed);
        _searching = true;
        try
        {
            var hits = await Backend.SearchDocsAsync(query, search.Token);
            (_hits, _searching) = (hits, false);
        }
        catch (OperationCanceledException)
        {
            // a newer search runs
        }
        finally
        {
            if (_search == search)
            {
                _search = null;
            }
        }
    }
}
