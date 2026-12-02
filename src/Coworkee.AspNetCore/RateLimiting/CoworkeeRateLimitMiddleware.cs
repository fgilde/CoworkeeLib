using System.Globalization;
using Coworkee.Contracts.RateLimiting;
using Coworkee.Core.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.AspNetCore.RateLimiting;

/// <summary>
/// Applies the rules of <see cref="IRateLimitRuleSource"/> to every request (after authentication): the limits of its endpoint, the most generous rule of
/// each for the caller, counted per caller; answers 429 with <c>Retry-After</c> and sends <c>RateLimit-Policy</c> / <c>RateLimit</c> (IETF draft
/// httpapi-ratelimit-headers) on limited routes. Async, unlike a partitioned limiter, so the caller's roles and groups and shared counters can be awaited.
/// </summary>
internal sealed class CoworkeeRateLimitMiddleware(RequestDelegate next, IRateLimitRuleSource source, IRateLimitCounters counters)
{
    // the probes of the template's MapDefaultEndpoints and a metrics scraper (often a middleware without endpoint): a strict rule must never fail them
    private static readonly PathString[] Probes = ["/health", "/alive", "/metrics"];

    public async Task InvokeAsync(HttpContext context)
    {
        if (Array.Exists(Probes, p => context.Request.Path.StartsWithSegments(p, StringComparison.OrdinalIgnoreCase)))
        {
            await next(context);
            return;
        }

        var rules = await source.GetAsync(context.RequestAborted);
        var limits = rules.IsEmpty ? [] : rules.Match(context.GetEndpoint(), context.Request.Method);
        if (limits.Count == 0)
        {
            await next(context);
            return;
        }

        var caller = context.RequestServices.GetRequiredService<ICurrentUser>();
        var audience = caller.UserId is { } userId && limits.Any(l => l.Any(r => r.HasAudience))
            ? await RateLimitAudience.GetAsync(context.RequestServices, caller.TenantId, userId, context.RequestAborted)
            : null;
        var applied = new List<(RateLimitRuleDto Rule, RateLimitLease Lease)>(limits.Count);
        foreach (var candidates in limits)
        {
            if (RateLimitRuleSet.MostGenerous(candidates, audience) is not { } rule)
            {
                continue;
            }

            var lease = await counters.AcquireAsync(CounterKey(rule, caller, context), rule, context.RequestAborted);
            applied.Add((rule, lease));
            if (!lease.Allowed)
            {
                WriteHeaders(context, applied);
                await CoworkeeRateLimiter.RejectAsync(context, lease.Reset);
                return;
            }
        }

        WriteHeaders(context, applied);
        await next(context);
    }

    private static string CounterKey(RateLimitRuleDto rule, ICurrentUser caller, HttpContext context) =>
        $"{rule.Name}:{rule.Algorithm}:{(long)rule.Window.TotalSeconds}:{Partition(rule, caller, context)}";

    private static string Partition(RateLimitRuleDto rule, ICurrentUser caller, HttpContext context) =>
        rule.Partition == RateLimitPartition.IpAddress ? $"ip:{context.Connection.RemoteIpAddress}"
        : caller.ApiKeyId is { } key ? $"key:{key}"
        : caller.UserId is { } user ? $"user:{user}"
        : caller.ClientId is { } client ? $"client:{caller.TenantId}:{client}"
        : $"ip:{context.Connection.RemoteIpAddress}";

    // RateLimit-Policy: "ai";q=30;w=60   RateLimit: "ai";r=29;t=60 (structured field lists, one item per limit)
    private static void WriteHeaders(HttpContext context, List<(RateLimitRuleDto Rule, RateLimitLease Lease)> applied)
    {
        if (applied.Count == 0)
        {
            return;
        }

        context.Response.Headers["RateLimit-Policy"] = string.Join(", ", applied.Select(a =>
            string.Create(CultureInfo.InvariantCulture, $"{Quote(a.Rule.Name)};q={a.Rule.PermitLimit};w={Seconds(a.Rule.Window)}")));
        context.Response.Headers["RateLimit"] = string.Join(", ", applied.Select(a =>
            string.Create(CultureInfo.InvariantCulture, $"{Quote(a.Rule.Name)};r={a.Lease.Remaining};t={Seconds(a.Lease.Reset)}")));
    }

    internal static long Seconds(TimeSpan value) => (long)Math.Ceiling(value.TotalSeconds);

    private static string Quote(string name) => $"\"{name.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)}\"";
}
