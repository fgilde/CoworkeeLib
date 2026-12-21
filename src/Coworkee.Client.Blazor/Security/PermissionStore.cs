using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Realtime;
using Coworkee.Contracts.Realtime;

namespace Coworkee.Client.Blazor.Security;

/// <summary>
/// The signed-in user's permissions, loaded once and reloaded when the server reports a change of roles, grants, memberships or
/// the active role; <see cref="Changed"/> lets navigation and page guards evaluate again. Only a refusal (401, 403) means no permissions: when the
/// server does not answer (5xx, no connection) the last known permissions stay, <see cref="Unavailable"/> says so and the load is tried again, so a
/// short outage neither empties the navigation nor sends the user to "you lack the permission". A reload caused by a realtime signal (or the retry)
/// keeps answering from the last known permissions and raises <see cref="Changed"/> only when the set or <see cref="Unavailable"/> differs, so pages
/// are not re-checked and remounted by unrelated changes.
/// </summary>
// the services, not the authentication state provider: the BFF's provider takes this store (a cycle in the constructors)
public sealed class PermissionStore(ICoworkeeApi api, RealtimeClient realtime, IServiceProvider? services = null) : IAsyncDisposable
{
    internal static TimeSpan Settle { get; set; } = TimeSpan.FromMilliseconds(250);

    /// <summary>How long the store waits before asking again after the server did not answer.</summary>
    internal static TimeSpan RetryAfter { get; set; } = TimeSpan.FromSeconds(5);

    private HashSet<string>? _known;
    private readonly List<IAsyncDisposable> _subscriptions = [];
    private Task<HashSet<string>>? _permissions;
    private Task? _subscribed;
    private bool _stale;
    private int _epoch;
    private CancellationTokenSource? _pending;

    /// <summary>
    /// The permission set or <see cref="Unavailable"/> changed, or an explicit <see cref="Reset"/> ran. Not "something identity-related changed": a role,
    /// group or membership change that leaves the user's permissions as they are does not raise it. Lists of roles or groups follow
    /// <see cref="RealtimeTopics.TenantPermissions"/> themselves (e.g. <c>RealtimeSubscription</c>, debounced).
    /// </summary>
    public event Action? Changed;

    /// <summary>The last load found the server unreachable; the permissions shown are the last known ones (or none before the first answer).</summary>
    public bool Unavailable { get; private set; }

    public async Task<bool> HasAsync(string permission) => (await GetAsync()).Contains(permission);

    /// <summary>
    /// Whether the last known permissions hold <paramref name="permission"/>, without waiting: for synchronous questions such as a file action's
    /// condition. False before the first load, which it starts.
    /// </summary>
    public bool HasKnown(string permission)
    {
        if (_known is null)
        {
            _ = GetAsync();
        }

        return _known?.Contains(permission) == true;
    }

    // known and not explicitly reset: answer from the last known set, a reload in the background does not block
    private Task<HashSet<string>> GetAsync() => _known is not null && !_stale ? Task.FromResult(_known) : _permissions ??= LoadAsync();

    /// <summary>Any or all of <paramref name="permissions"/>; an empty list restricts nothing.</summary>
    public async Task<bool> HasAsync(IReadOnlyCollection<string> permissions, PermissionMatch match)
    {
        if (permissions.Count == 0)
        {
            return true;
        }

        var granted = await GetAsync();
        return match == PermissionMatch.All ? permissions.All(granted.Contains) : permissions.Any(granted.Contains);
    }

    /// <summary>
    /// Drops the permissions and notifies: the next question waits for a fresh load. For explicit callers whose action changes the permissions
    /// (role switch, retry from the "not allowed" page). The realtime signal does not use it; it reloads while the last known set keeps answering.
    /// </summary>
    public void Reset()
    {
        _permissions = null;
        _stale = true;
        _epoch++;
        Changed?.Invoke();
    }

    public async ValueTask DisposeAsync()
    {
        _pending?.Cancel();
        foreach (var subscription in _subscriptions)
        {
            await subscription.DisposeAsync();
        }
    }

    private async Task ReloadAsync()
    {
        var epoch = _epoch;
        var before = _known;
        var wasUnavailable = Unavailable;
        var loaded = await LoadAsync();
        if (epoch != _epoch)
        {
            return; // an explicit Reset happened meanwhile and wins
        }

        _permissions = Task.FromResult(loaded);
        if (Unavailable != wasUnavailable || !(before ?? []).SetEquals(_known ?? []))
        {
            Changed?.Invoke();
        }
    }

    private async Task<HashSet<string>> LoadAsync()
    {
        // signed out nobody holds a permission: no question the server answers with 401
        if (!await services.IsSignedInAsync())
        {
            return new HashSet<string>(StringComparer.Ordinal);
        }

        await (_subscribed ??= SubscribeAsync());
        var epoch = _epoch;
        try
        {
            var loaded = new HashSet<string>(await api.GetMyPermissionsAsync(), StringComparer.Ordinal);
            if (epoch == _epoch)
            {
                _known = loaded;
                Unavailable = false;
                _stale = false;
            }

            return loaded;
        }
        catch (ApiException exception) when (exception.Status is 401 or 403)
        {
            if (epoch == _epoch)
            {
                _known = null;
                Unavailable = false;
                _stale = false;
            }

            return new HashSet<string>(StringComparer.Ordinal);
        }
        // TaskCanceledException: the HttpClient timeout, a server that does not answer like any other
        catch (Exception exception) when (exception is ApiException or HttpRequestException or TaskCanceledException)
        {
            if (epoch == _epoch)
            {
                Unavailable = true;
                _stale = false;
                _ = RetryAsync();
            }

            return _known ?? new HashSet<string>(StringComparer.Ordinal);
        }
    }

    private async Task RetryAsync()
    {
        _pending?.Cancel();
        var pending = _pending = new CancellationTokenSource();
        try
        {
            await Task.Delay(RetryAfter, pending.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        await ReloadAsync();
    }

    private async Task SubscribeAsync()
    {
        foreach (var topic in new[] { RealtimeTopics.TenantPermissions, RealtimeTopics.GlobalPermissions })
        {
            _subscriptions.Add(await realtime.SubscribeAsync(topic, _ => SettleAsync()));
        }
    }

    // a role save touches several rows; one reload for the burst
    private async Task SettleAsync()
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

        try
        {
            await ReloadAsync();
            await realtime.ResubscribeAsync();
        }
        catch (Exception)
        {
            // the next signal or retry reloads; an unobserved fault would only be lost
        }
    }
}
