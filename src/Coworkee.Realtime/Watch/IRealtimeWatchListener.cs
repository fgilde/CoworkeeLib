namespace Coworkee.Realtime.Watch;

/// <summary>
/// Hears what the watches (AddRealtimeWatch) find, next to the pages that follow a set: webhooks turn the changed rows into events. A set a listener
/// wants is read while nobody follows it too, so nothing between two looks is missed; the rows are read once per look for pages and listeners.
/// </summary>
public interface IRealtimeWatchListener
{
    /// <summary>Whether the watch of <paramref name="entityType"/> should read although no page follows it; asked before each look, so keep it cheap (cached).</summary>
    ValueTask<bool> WantsAsync(Type entityType, CancellationToken cancellationToken);

    /// <summary>The rows one look found changed (never the first look, which only takes the newest date; none when a look found more than the watch sends one by one).</summary>
    Task ChangedAsync(Type entityType, IReadOnlyList<RealtimeWatchChange> changes, CancellationToken cancellationToken);
}
