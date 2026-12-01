using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Realtime;
using Coworkee.Contracts.Realtime;
using Microsoft.Extensions.Logging;

namespace Coworkee.Client.Blazor.Components.Groups;

/// <summary>
/// The groups of the signed-in user and all their ancestors, for entries limited to groups (<see cref="Contains"/>). Loaded once, reloaded on the
/// signals <see cref="GroupScopeState"/> follows; <see cref="Changed"/> fires only when the set differs.
/// </summary>
public sealed class GroupLineage(ICoworkeeApi api, RealtimeClient realtime, ILogger<GroupLineage> logger) : IAsyncDisposable
{
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(250);
    private readonly SemaphoreSlim _loading = new(1, 1);
    private IReadOnlySet<Guid>? _lineage;
    private Task? _subscribing;
    private IAsyncDisposable? _tenant, _global;
    private CancellationTokenSource? _pending;
    private volatile bool _disposed;

    public event Action? Changed;

    /// <summary>Loads once; a failed first load returns an empty set for this call only and is retried by the next one.</summary>
    public async Task<IReadOnlySet<Guid>> GetAsync()
    {
        if (_lineage is { } loaded)
        {
            return loaded;
        }

        _subscribing ??= SubscribeAsync();
        await LoadAsync();
        return _lineage ?? new HashSet<Guid>();
    }

    /// <summary>True when one of <paramref name="groups"/> is in the lineage; false before <see cref="GetAsync"/> has loaded it.</summary>
    public bool Contains(IEnumerable<Guid> groups) => _lineage is { } l && groups.Any(l.Contains);

    public async ValueTask DisposeAsync()
    {
        _disposed = true;
        _pending?.Cancel();
        _pending?.Dispose();
        if (_subscribing is { } subscribing)
        {
            try
            {
                await subscribing;
            }
            catch (Exception)
            {
                // logged by SubscribeAsync
            }
        }

        foreach (var subscription in new[] { _tenant, _global }.OfType<IAsyncDisposable>())
        {
            await subscription.DisposeAsync();
        }
    }

    private async Task LoadAsync()
    {
        await _loading.WaitAsync();
        try
        {
            IReadOnlySet<Guid> loaded;
            try
            {
                loaded = (await api.GetMyGroupLineageAsync()).ToHashSet();
            }
            catch (Exception exception) when (exception is ApiException or HttpRequestException)
            {
                // signed out, no identity API or server down: keep what is there (nothing: the next GetAsync tries again)
                logger.LogDebug(exception, "The group lineage did not load");
                return;
            }

            var before = _lineage;
            _lineage = loaded;
            if (before is not null && !before.SetEquals(loaded) && !_disposed)
            {
                Changed?.Invoke();
            }
        }
        finally
        {
            _loading.Release();
        }
    }

    private async Task SubscribeAsync()
    {
        try
        {
            _tenant = await realtime.SubscribeAsync(RealtimeTopics.TenantPermissions, _ => ReloadAsync());
            _global = await realtime.SubscribeAsync(RealtimeTopics.GlobalPermissions, _ => ReloadAsync());
        }
        catch (Exception exception)
        {
            // the hub may be down: the lineage then stays as loaded
            logger.LogWarning(exception, "The group lineage does not follow realtime signals");
        }
    }

    private async Task ReloadAsync()
    {
        if (_disposed)
        {
            return;
        }

        _pending?.Cancel();
        var previous = _pending;
        var pending = _pending = new CancellationTokenSource();
        previous?.Dispose();
        try
        {
            await Task.Delay(Settle, pending.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (!_disposed)
        {
            await LoadAsync();
        }
    }
}
