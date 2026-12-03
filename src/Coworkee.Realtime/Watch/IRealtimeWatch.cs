namespace Coworkee.Realtime.Watch;

/// <summary>One watched set (AddRealtimeWatch): reads the rows that changed since a date.</summary>
internal interface IRealtimeWatch
{
    Type EntityType { get; }

    TimeSpan Interval { get; }

    /// <summary>How far back a restarted watch goes on from its stored place at most (RealtimeWatchBuilder.CatchUp).</summary>
    TimeSpan CatchUp { get; }

    /// <param name="since">The watermark of the last look; null for the first look, which only takes the newest date.</param>
    /// <param name="complete">A listener wants every row: more rows than the most events are sent in chunks, oldest first, instead of one event for the set.</param>
    Task<RealtimeWatchRound> ReadAsync(IServiceProvider services, DateTimeOffset? since, bool complete, CancellationToken cancellationToken);
}
