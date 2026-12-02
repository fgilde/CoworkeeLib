using System.Collections.Concurrent;
using Coworkee.Contracts.RateLimiting;

namespace Coworkee.AspNetCore.RateLimiting;

/// <summary>Counts requests per rule and caller: in memory per instance, or in Redis shared by all instances (Coworkee.Realtime, with a <c>redis</c> connection string).</summary>
public interface IRateLimitCounters
{
    /// <summary>Counts a request against <paramref name="rule"/> under <paramref name="key"/> (rule and caller) unless it is over the limit.</summary>
    ValueTask<RateLimitLease> AcquireAsync(string key, RateLimitRuleDto rule, CancellationToken cancellationToken);
}

/// <param name="Reset">Until the window renews; on a refusal how long to wait (Retry-After).</param>
public readonly record struct RateLimitLease(bool Allowed, int Remaining, TimeSpan Reset);

/// <summary>The window arithmetic both counters share, so in-memory and Redis counting agree.</summary>
public static class RateLimitWindows
{
    /// <param name="count">The requests of the window, this one included (also when refused).</param>
    public static RateLimitLease Fixed(int limit, long count, TimeSpan untilReset) =>
        new(count <= limit, (int)Math.Max(0, limit - count), untilReset);

    /// <summary>The previous window counts by the share of it still inside the sliding window.</summary>
    public static double Estimate(TimeSpan window, long previous, long current, TimeSpan elapsed) =>
        previous * (window - elapsed).TotalMilliseconds / window.TotalMilliseconds + current;

    public static bool SlidingAllows(int limit, TimeSpan window, long previous, long current, TimeSpan elapsed) =>
        Estimate(window, previous, current, elapsed) + 1 <= limit;

    /// <param name="current">The current window's requests after this one was counted (when allowed).</param>
    public static RateLimitLease Sliding(int limit, TimeSpan window, long previous, long current, TimeSpan elapsed, bool allowed)
    {
        var remaining = (int)Math.Max(0, Math.Floor(limit - Estimate(window, previous, current, elapsed)));
        var left = window - elapsed;
        if (allowed)
        {
            return new(true, remaining, left);
        }

        // when the next request fits: after the previous window's share has faded enough, or (current window full) after the window turns and the
        // then previous window has faded enough
        var wait = current + 1 > limit
            ? left + window * Math.Max(0, 1 - (limit - 1d) / current)
            : TimeSpan.FromTicks(Math.Min(left.Ticks, Math.Max(0, (left - window * ((limit - 1d - current) / previous)).Ticks)));
        return new(false, remaining, wait);
    }
}

/// <summary>Counters of this instance; with several instances each one has the full budget.</summary>
// ponytail: a counter lives until its window ends (up to a day), so many distinct IP addresses under a long per-IP rule grow the dictionary meanwhile;
// cap the entries (oldest first) if that ever matters, or use Redis

public sealed class MemoryRateLimitCounters(TimeProvider clock) : IRateLimitCounters
{
    private static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(1);
    private readonly ConcurrentDictionary<string, Counter> _counters = new(StringComparer.Ordinal);
    private long _sweepAt;

    public ValueTask<RateLimitLease> AcquireAsync(string key, RateLimitRuleDto rule, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        Sweep(now);
        var counter = _counters.GetOrAdd(key, _ => new Counter());
        lock (counter)
        {
            return ValueTask.FromResult(rule.Algorithm == RateLimitAlgorithm.SlidingWindow ? counter.Sliding(rule, now) : counter.Fixed(rule, now));
        }
    }

    // ponytail: a sweep may drop a counter another request is just using (that request's count is lost); harmless next to a per-entry lifetime
    private void Sweep(DateTimeOffset now)
    {
        var due = Interlocked.Read(ref _sweepAt);
        if (now.UtcTicks < due || Interlocked.CompareExchange(ref _sweepAt, now.Add(SweepInterval).UtcTicks, due) != due)
        {
            return;
        }

        foreach (var (key, counter) in _counters)
        {
            if (counter.Expires <= now)
            {
                _counters.TryRemove(key, out _);
            }
        }
    }

    private sealed class Counter
    {
        private long _window = long.MinValue;
        private long _current;
        private long _previous;
        private DateTimeOffset _resetAt;

        public DateTimeOffset Expires { get; private set; }

        public RateLimitLease Fixed(RateLimitRuleDto rule, DateTimeOffset now)
        {
            if (now >= _resetAt)
            {
                _current = 0;
                _resetAt = now + rule.Window;
            }

            Expires = _resetAt;
            return RateLimitWindows.Fixed(rule.PermitLimit, ++_current, _resetAt - now);
        }

        // windows aligned to the clock (as in Redis), the previous one weighted by its share still inside
        public RateLimitLease Sliding(RateLimitRuleDto rule, DateTimeOffset now)
        {
            var size = (long)rule.Window.TotalMilliseconds;
            var nowMs = now.ToUnixTimeMilliseconds();
            var window = nowMs / size;
            if (window != _window)
            {
                _previous = window == _window + 1 ? _current : 0;
                _current = 0;
                _window = window;
            }

            var elapsed = TimeSpan.FromMilliseconds(nowMs - window * size);
            var allowed = RateLimitWindows.SlidingAllows(rule.PermitLimit, rule.Window, _previous, _current, elapsed);
            if (allowed)
            {
                _current++;
            }

            Expires = DateTimeOffset.FromUnixTimeMilliseconds((window + 2) * size);
            return RateLimitWindows.Sliding(rule.PermitLimit, rule.Window, _previous, _current, elapsed, allowed);
        }
    }
}
