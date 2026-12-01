using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Realtime;
using Coworkee.Contracts.Realtime;

namespace Coworkee.Client.Blazor.Components.Groups;

/// <summary>
/// The groups of the signed-in user and all their ancestors, for entries limited to groups (<see cref="Contains"/>). Loaded once, reloaded on the
/// signals <see cref="GroupScopeState"/> follows; <see cref="Changed"/> fires only when the set differs.
/// </summary>
public sealed class GroupLineage(ICoworkeeApi api, RealtimeClient realtime) : IAsyncDisposable
{
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(250);
    private readonly SemaphoreSlim _loading = new(1, 1);
    private IReadOnlySet<Guid>? _lineage;
    private Task? _subscribing;
    private IAsyncDisposable? _tenant, _global;
    private CancellationTokenSource? _pending;

    public event Action? Changed;

    public async Task<IReadOnlySet<Guid>> GetAsync()
    {
        if (_lineage is { } loaded)
        {
            return loaded;
        }

        _subscribing ??= SubscribeAsync();
        return await LoadAsync();
    }

    /// <summary>True when one of <paramref name="groups"/> is in the lineage; false before <see cref="GetAsync"/> has loaded it.</summary>
    public bool Contains(IEnumerable<Guid> groups) => _lineage is { } l && groups.Any(l.Contains);

    public async ValueTask DisposeAsync()
    {
        _pending?.Cancel();
        foreach (var subscription in new[] { _tenant, _global }.OfType<IAsyncDisposable>())
        {
            await subscription.DisposeAsync();
        }
    }

    private async Task<IReadOnlySet<Guid>> LoadAsync()
    {
        await _loading.WaitAsync();
        try
        {
            var before = _lineage;
            try
            {
                _lineage = (await api.GetMyGroupLineageAsync()).ToHashSet();
            }
            catch (ApiException)
            {
                // signed out or no identity API: no groups
                _lineage ??= new HashSet<Guid>();
            }

            if (before is not null && !before.SetEquals(_lineage))
            {
                Changed?.Invoke();
            }

            return _lineage;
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
        catch (Exception)
        {
            // the hub may be down: the lineage then stays as loaded
        }
    }

    private async Task ReloadAsync()
    {
        _pending?.Cancel();
        var pending = _pending = new CancellationTokenSource();
        try
        {
            await Task.Delay(Settle, pending.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        await LoadAsync();
    }
}
