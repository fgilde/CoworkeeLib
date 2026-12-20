using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.DynamicEntities.Api;
using Coworkee.Client.Blazor.Realtime;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts.DynamicEntities;

namespace Coworkee.Client.Blazor.DynamicEntities.Runtime;

/// <summary>
/// The schemas whose records the user may see, loaded once and again whenever a schema is published, changed or archived
/// (<see cref="DynamicEntitiesTopics.Schemas"/>), the user's permissions change or the hub comes back. <see cref="Changed"/> lets the navigation, open
/// lists and dialogs follow without a reload of the page. While the server does not answer the last known schemas stay.
/// </summary>
public sealed class DynamicSchemaStore(IDynamicEntitiesApi api, RealtimeClient realtime, PermissionStore permissions) : IAsyncDisposable
{
    private Task<IReadOnlyList<DynamicSchemaDescriptionDto>>? _load;
    private IAsyncDisposable? _subscription;
    private bool _following;
    private bool _failed;

    /// <summary>The schemas were loaded again; what was built from them (row types, columns, menu entries) may differ.</summary>
    public event Action? Changed;

    /// <summary>What the last load answered, without waiting; empty before the first one.</summary>
    public IReadOnlyList<DynamicSchemaDescriptionDto> Loaded { get; private set; } = [];

    public Task<IReadOnlyList<DynamicSchemaDescriptionDto>> AllAsync() =>
        // a load the server did not answer is asked again by the next question
        _load is null || (_failed && _load.IsCompleted) ? _load = LoadAsync() : _load;

    /// <summary>
    /// Loads the schemas unless they are loaded, and raises <see cref="Changed"/> once they are: for who can only read <see cref="Loaded"/> and
    /// cannot wait (the menu). A load the server did not answer is tried again by the next call and raises nothing; it never throws.
    /// </summary>
    public async Task StartAsync()
    {
        if (_load is not null && !(_failed && _load.IsCompleted))
        {
            return;
        }

        try
        {
            await AllAsync();
            if (!_failed)
            {
                Changed?.Invoke();
            }
        }
        catch (Exception)
        {
            // the hub did not take the subscription, or a reader of Changed failed: nobody waits for this call, the next one starts again
            (_load, _failed) = (null, false);
        }
    }

    /// <summary>By entity set, else by the key of the schema; without regard to case, as the server finds a set.</summary>
    public async Task<DynamicSchemaDescriptionDto?> FindAsync(string set)
    {
        var all = await AllAsync();
        return all.FirstOrDefault(s => string.Equals(s.EntitySet, set, StringComparison.OrdinalIgnoreCase))
            ?? all.FirstOrDefault(s => string.Equals(s.Key, set, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Loads the schemas again and raises <see cref="Changed"/>; also for a caller the server told that the schemas changed (409
    /// <see cref="IDynamicEntitiesApi.SchemaChanged"/>). Topics are subscribed again: the server takes none back and gives none by itself, so the
    /// records of a schema that is new to the user are followed from now on.
    /// </summary>
    public async Task ReloadAsync()
    {
        var load = _load = LoadAsync();
        await load;
        if (!ReferenceEquals(load, _load))
        {
            // a newer signal came meanwhile: its load tells
            return;
        }

        await realtime.ResubscribeAsync();
        Changed?.Invoke();
    }

    public async ValueTask DisposeAsync()
    {
        if (_following)
        {
            permissions.Changed -= Follow;
            realtime.Reconnected -= ReloadAsync;
        }

        if (_subscription is { } subscription)
        {
            await subscription.DisposeAsync();
        }
    }

    private async Task<IReadOnlyList<DynamicSchemaDescriptionDto>> LoadAsync()
    {
        if (!_following)
        {
            _following = true;
            permissions.Changed += Follow;
            realtime.Reconnected += ReloadAsync;
            try
            {
                // signed out the hub is never started; signing in loads the app anew
                _subscription = await realtime.SubscribeAsync(DynamicEntitiesTopics.Schemas, _ => ReloadAsync());
            }
            catch
            {
                // not followed after all: the next load subscribes again
                _following = false;
                permissions.Changed -= Follow;
                realtime.Reconnected -= ReloadAsync;
                throw;
            }
        }

        try
        {
            var loaded = await api.GetDescriptionsAsync();
            _failed = false;
            return Loaded = loaded;
        }
        catch (ApiException exception) when (exception.Status is 401 or 403)
        {
            _failed = false;
            return Loaded = [];
        }
        // TaskCanceledException: the HttpClient timeout, a server that does not answer like any other
        catch (Exception exception) when (exception is ApiException or HttpRequestException or TaskCanceledException)
        {
            _failed = true;
            return Loaded;
        }
    }

    // nobody waits for it: what fails here is tried again by the next signal
    private async void Follow()
    {
        try
        {
            await ReloadAsync();
        }
        catch (Exception)
        {
        }
    }
}
