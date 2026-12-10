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
    private string? _user;
    private string? _wanted;
    private bool _pending;

    /// <summary>
    /// Follows <paramref name="set"/> as the signed-in user; another set or another user ends the old subscription first. A call while one runs
    /// only names the wanted set: the running one follows that set as the user signed in when it ends.
    /// </summary>
    public async Task FollowAsync(HttpClient api, IWidgetSession session, string set, Func<Task> changed)
    {
        _wanted = set;
        var user = WidgetUser.SignedIn(session);
        if (_pending || (_follow is not null && _followed == set && _user == user)) return;
        _pending = true; // before the first await: a second call meanwhile must not subscribe too
        IAsyncDisposable? follow = null;
        try
        {
            await StopAsync();
            if (user is not null && !string.IsNullOrEmpty(set))
            {
                _sets ??= await LibraryWidgetData.SetsAsync(api);
                if (_sets is not null && _sets.TryGetValue(set, out var type)) follow = await subscribe(RealtimeTopics.Type(type), changed);
            }
        }
        finally
        {
            _pending = false;
        }

        // ponytail: the same user signing out and in again while this runs counts as unchanged, so the subscription made before the sign-out is
        // kept although the hub dropped it; a sign-in generation on the session would tell the two apart
        var now = WidgetUser.SignedIn(session);
        if (follow is not null && now == user && _wanted == set)
        {
            (_follow, _followed, _user) = (follow, set, user);
            return;
        }

        // signed out, another user (whose sign-in dropped the old user's topics) or another set while subscribing
        if (follow is not null) await follow.DisposeAsync();
        if (now is not null && _wanted is { Length: > 0 } wanted && (now != user || wanted != set)) await FollowAsync(api, session, wanted, changed);
    }

    /// <summary>Ends the subscription (sign-out); the next <see cref="FollowAsync"/> subscribes again.</summary>
    public async Task StopAsync()
    {
        var follow = _follow;
        (_follow, _followed, _user) = (null, null, null);
        if (follow is not null) await follow.DisposeAsync();
    }
}
