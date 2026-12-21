using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Coworkee.Client.Blazor.Search;
using Coworkee.Contracts.Search;

namespace Coworkee.Client.Blazor.Tests;

/// <summary>Streams what the test pushes, when it pushes it; <see cref="Complete"/> ends the stream.</summary>
public sealed class FakeGlobalSearchApi : IGlobalSearchApi
{
    private Channel<GlobalSearchEvent> _events = Channel.CreateUnbounded<GlobalSearchEvent>();

    public List<string> Queries { get; } = [];

    /// <summary>On: the stream goes on after its search was cancelled, until <see cref="Complete"/> (a server slow to notice the cancellation).</summary>
    public bool IgnoresCancellation { get; set; }

    public List<GlobalSearchProviderDto> Providers { get; } = [];

    public void Push(GlobalSearchHit hit) => _events.Writer.TryWrite(new GlobalSearchEvent(hit.Provider, hit));

    public void Complete()
    {
        _events.Writer.TryComplete();
        _events = Channel.CreateUnbounded<GlobalSearchEvent>();
    }

    public async IAsyncEnumerable<GlobalSearchEvent> StreamAsync(string text, IReadOnlyCollection<string>? types = null, int? limit = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        Queries.Add(text);
        await foreach (var found in _events.Reader.ReadAllAsync(IgnoresCancellation ? CancellationToken.None : cancellationToken))
        {
            yield return found;
        }
    }

    public Dictionary<string, IReadOnlyList<string>> SearchFields { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> GetSearchFieldsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyDictionary<string, IReadOnlyList<string>>>(SearchFields);

    public Task<IReadOnlyList<GlobalSearchProviderDto>> GetProvidersAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<GlobalSearchProviderDto>>(Providers);
}
