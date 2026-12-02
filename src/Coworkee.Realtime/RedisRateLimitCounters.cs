using Coworkee.AspNetCore.RateLimiting;
using Coworkee.Contracts.RateLimiting;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace Coworkee.Realtime;

/// <summary>
/// Rate limit counters in Redis: one budget per rule and caller across all instances, counted by an atomic script per request. Fixed window: INCR, the
/// key expires one window after the first request. Sliding window: one key per clock-aligned window, the previous window weighted by its share still
/// inside (Redis time, so the instances' clocks do not matter). While Redis fails, each instance counts on its own for a while (logged), never a 500.
/// </summary>
internal sealed partial class RedisRateLimitCounters(IConnectionMultiplexer redis, TimeProvider clock, ILogger<RedisRateLimitCounters> logger) : IRateLimitCounters
{
    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(30);

    // a request waits no longer for Redis than this (the connection's own timeout is seconds, and it queues commands while it reconnects)
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);

    private const string FixedScript = """
        local count = redis.call('INCR', KEYS[1])
        local ttl = redis.call('PTTL', KEYS[1])
        if ttl < 0 then
          redis.call('PEXPIRE', KEYS[1], ARGV[1])
          ttl = tonumber(ARGV[1])
        end
        return {count, ttl}
        """;

    private const string SlidingScript = """
        local time = redis.call('TIME')
        local now = tonumber(time[1]) * 1000 + math.floor(tonumber(time[2]) / 1000)
        local size = tonumber(ARGV[1])
        local limit = tonumber(ARGV[2])
        local window = math.floor(now / size)
        local elapsed = now - window * size
        local key = KEYS[1] .. ':' .. string.format('%d', window)
        local previous = tonumber(redis.call('GET', KEYS[1] .. ':' .. string.format('%d', window - 1)) or '0')
        local current = tonumber(redis.call('GET', key) or '0')
        local allowed = 0
        if previous * (size - elapsed) / size + current + 1 <= limit then
          current = redis.call('INCR', key)
          redis.call('PEXPIRE', key, size * 2)
          allowed = 1
        end
        return {allowed, current, previous, elapsed}
        """;

    private readonly MemoryRateLimitCounters _fallback = new(clock);
    private long _pausedUntil;

    public async ValueTask<RateLimitLease> AcquireAsync(string key, RateLimitRuleDto rule, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        if (now.UtcTicks < Interlocked.Read(ref _pausedUntil))
        {
            return await _fallback.AcquireAsync(key, rule, cancellationToken);
        }

        try
        {
            // the hash tag keeps a sliding window's keys in one cluster slot
            RedisKey redisKey = $"coworkee:rate-limit:{{{key}}}";
            var size = (long)rule.Window.TotalMilliseconds;
            var database = redis.GetDatabase();
            if (rule.Algorithm == RateLimitAlgorithm.SlidingWindow)
            {
                var sliding = (RedisResult[])(await database.ScriptEvaluateAsync(SlidingScript, [redisKey], [size, rule.PermitLimit]).WaitAsync(Timeout, cancellationToken))!;
                return RateLimitWindows.Sliding(rule.PermitLimit, rule.Window, (long)sliding[2], (long)sliding[1], TimeSpan.FromMilliseconds((long)sliding[3]),
                    (long)sliding[0] == 1);
            }

            var fixedWindow = (RedisResult[])(await database.ScriptEvaluateAsync(FixedScript, [redisKey], [size]).WaitAsync(Timeout, cancellationToken))!;
            return RateLimitWindows.Fixed(rule.PermitLimit, (long)fixedWindow[0], TimeSpan.FromMilliseconds((long)fixedWindow[1]));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Interlocked.Exchange(ref _pausedUntil, now.Add(Pause).UtcTicks);
            LogUnavailable(logger, exception, Pause.TotalSeconds);
            return await _fallback.AcquireAsync(key, rule, cancellationToken);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Redis does not answer the rate limit counters; this instance counts on its own for {Seconds} s (limits per instance meanwhile).")]
    private static partial void LogUnavailable(ILogger logger, Exception exception, double seconds);
}
