using System.Collections.Concurrent;
using Coworkee.Contracts.RateLimiting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Coworkee.AspNetCore.RateLimiting;

/// <summary>Counts requests per rule and caller: in memory per instance, or in Redis shared by all instances (Coworkee.Realtime, with a <c>redis</c> connection string).</summary>
public interface IRateLimitCounters
{
    /// <summary>Counts a request against <paramref name="rule"/> under <paramref name="key"/> (rule and caller) unless it is over the limit.</summary>
    ValueTask<RateLimitLease> AcquireAsync(string key, RateLimitRuleDto rule, CancellationToken cancellationToken);

    /// <summary>True while new callers pass uncounted because the in-memory counters are full (<see cref="CoworkeeRateLimitOptions.MaxMemoryCounters"/>).</summary>
    bool IsFull => false;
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

/// <summary>
/// Counters of this instance; with several instances each one has the full budget. At most <c>maxCounters</c> callers and rules are counted at once
/// (<see cref="CoworkeeRateLimitOptions.MaxMemoryCounters"/>): while that many have a running window, requests of new callers pass uncounted (logged
/// once a minute) rather than letting the memory grow, for example under a per-IP rule with a long window and changing addresses.
/// </summary>
public sealed partial class MemoryRateLimitCounters(TimeProvider clock, int maxCounters = CoworkeeRateLimitOptions.DefaultMaxMemoryCounters, ILogger? logger = null)
    : IRateLimitCounters
{
    private static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(1);

    // while full, expired counters are swept more often, so new callers are counted again soon
    private static readonly TimeSpan FullSweepInterval = TimeSpan.FromSeconds(1);

    private readonly ConcurrentDictionary<string, Counter> _counters = new(StringComparer.Ordinal);
    private readonly ILogger _logger = logger ?? NullLogger.Instance;
    private int _count; // ConcurrentDictionary.Count takes every lock
    private long _sweptAt;
    private long _fullLoggedAt = long.MinValue;

    /// <summary>The counters held now.</summary>
    public int Count => Volatile.Read(ref _count);

    public bool IsFull => Count >= maxCounters;

    public ValueTask<RateLimitLease> AcquireAsync(string key, RateLimitRuleDto rule, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        SweepIfDue(now, SweepInterval);
        if (!_counters.TryGetValue(key, out var counter))
        {
            if (Count >= maxCounters)
            {
                SweepIfDue(now, FullSweepInterval);
                LogFullOncePerMinute(now);
                return ValueTask.FromResult(new RateLimitLease(true, rule.PermitLimit, rule.Window));
            }

            var added = new Counter();
            if (_counters.TryAdd(key, added))
            {
                Interlocked.Increment(ref _count);
                counter = added;
            }
            else
            {
                counter = _counters.GetOrAdd(key, added);
            }
        }

        lock (counter)
        {
            return ValueTask.FromResult(rule.Algorithm == RateLimitAlgorithm.SlidingWindow ? counter.Sliding(rule, now) : counter.Fixed(rule, now));
        }
    }

    // on the thread pool, not on the request that finds it due: O(counters)
    private void SweepIfDue(DateTimeOffset now, TimeSpan interval)
    {
        var last = Interlocked.Read(ref _sweptAt);
        if (now.UtcTicks - last >= interval.Ticks && Interlocked.CompareExchange(ref _sweptAt, now.UtcTicks, last) == last)
        {
            ThreadPool.UnsafeQueueUserWorkItem(static state => state.Self.Sweep(state.Now), (Self: this, Now: now), preferLocal: false);
        }
    }

    // ponytail: a sweep may drop a counter another request is just using (that request's count is lost); harmless next to a per-entry lifetime
    private void Sweep(DateTimeOffset now)
    {
        foreach (var (key, counter) in _counters)
        {
            if (counter.ExpiresTicks <= now.UtcTicks && _counters.TryRemove(key, out _))
            {
                Interlocked.Decrement(ref _count);
            }
        }
    }

    private void LogFullOncePerMinute(DateTimeOffset now)
    {
        var last = Interlocked.Read(ref _fullLoggedAt);
        if ((last == long.MinValue || now.UtcTicks - last >= SweepInterval.Ticks) && Interlocked.CompareExchange(ref _fullLoggedAt, now.UtcTicks, last) == last)
        {
            LogFull(_logger, maxCounters);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The in-memory rate limit counters are full ({Max} callers with a running window); requests of new callers pass uncounted until windows end. Raise Coworkee:RateLimiting:MaxMemoryCounters or use Redis.")]
    private static partial void LogFull(ILogger logger, int max);

    private sealed class Counter
    {
        private long _window = long.MinValue;
        private long _current;
        private long _previous;
        private DateTimeOffset _resetAt;

        // read by the sweep without the lock: ticks, so it never reads half a value; a new counter does not expire before its first request
        private long _expires = long.MaxValue;

        public long ExpiresTicks => Volatile.Read(ref _expires);

        public RateLimitLease Fixed(RateLimitRuleDto rule, DateTimeOffset now)
        {
            if (now >= _resetAt)
            {
                _current = 0;
                _resetAt = now + rule.Window;
            }

            Volatile.Write(ref _expires, _resetAt.UtcTicks);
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

            Volatile.Write(ref _expires, DateTimeOffset.FromUnixTimeMilliseconds((window + 2) * size).UtcTicks);
            return RateLimitWindows.Sliding(rule.PermitLimit, rule.Window, _previous, _current, elapsed, allowed);
        }
    }
}
