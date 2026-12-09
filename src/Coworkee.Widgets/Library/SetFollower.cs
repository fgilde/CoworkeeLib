using Coworkee.Contracts.Realtime;

namespace Coworkee.Widgets.Library;

/// <summary>
/// The realtime subscription of the table and the record: the topic of their set's rows (<c>RealtimeTopics.Type</c>, the type from
/// <c>api/v1/widgets</c>), one at a time, none while signed out. Overlapping calls (first render and a sign-in) make one subscription.
/// </summary>
internal sealed class SetFollower(Func<string, Func<Task>, Task<IAsyncDisposable?>> subscribe)
{
    private IReadOnlyDictionary<string, string>? _sets;
    private IAsyncDisposable? _follow;
    private string? _followed;
    private string? _wanted;
    private bool _pending;

    /// <summary>Follows <paramref name="set"/> when signed in; another set ends the old subscription first.</summary>
    public async Task FollowAsync(HttpClient api, IWidgetSession session, string set, Func<Task> changed)
    {
        _wanted = set;
        if (_pending || (_follow is not null && _followed == set)) return; // a running call picks up the wanted set when it ends
        await StopAsync();
        if (!session.IsSignedIn || string.IsNullOrEmpty(set)) return;
        _pending = true;
        IAsyncDisposable? follow = null;
        try
        {
            _sets ??= await LibraryWidgetData.SetsAsync(api);
            if (_sets is not null && _sets.TryGetValue(set, out var type)) follow = await subscribe(RealtimeTopics.Type(type), changed);
        }
        finally
        {
            _pending = false;
        }

        if (follow is not null && session.IsSignedIn && _wanted == set)
        {
            (_follow, _followed) = (follow, set);
            return;
        }

        // signed out or another set while subscribing
        if (follow is not null) await follow.DisposeAsync();
        if (session.IsSignedIn && _wanted != set && _wanted is not null) await FollowAsync(api, session, _wanted, changed);
    }

    /// <summary>Ends the subscription (sign-out); the next <see cref="FollowAsync"/> subscribes again.</summary>
    public async Task StopAsync()
    {
        var follow = _follow;
        (_follow, _followed) = (null, null);
        if (follow is not null) await follow.DisposeAsync();
    }
}
