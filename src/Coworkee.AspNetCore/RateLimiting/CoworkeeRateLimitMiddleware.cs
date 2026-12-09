using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Coworkee.AspNetCore.Http;
using Coworkee.Contracts.RateLimiting;
using Coworkee.Contracts.Widgets;
using Coworkee.Core.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.AspNetCore.RateLimiting;

/// <summary>
/// Applies the rules of <see cref="IRateLimitRuleSource"/> to every request (after authentication): the limits of its endpoint, the most generous rule of
/// each for the caller, counted per caller; answers 429 with <c>Retry-After</c> and sends <c>RateLimit-Policy</c> / <c>RateLimit</c> (IETF draft
/// httpapi-ratelimit-headers) on limited routes. Async, unlike a partitioned limiter, so the caller's roles and groups and shared counters can be awaited.
/// </summary>
internal sealed class CoworkeeRateLimitMiddleware(RequestDelegate next, IRateLimitRuleSource source, IRateLimitCounters counters, IOptions<CoworkeeRateLimitOptions> options)
{
    public async Task InvokeAsync(HttpContext context)
    {
        // a probe without endpoint (a metrics scraper is often a middleware); probe endpoints are never limited by Match, a catch-all route
        // ({*path}) on a probe path is
        var endpoint = context.GetEndpoint();
        if (endpoint is null && RateLimitRuleSet.IsProbe(context.Request.Path))
        {
            await next(context);
            return;
        }

        var rules = await source.GetAsync(context.RequestAborted);
        var limits = rules.IsEmpty ? [] : rules.Match(endpoint, context.Request.Method);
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

            var lease = await counters.AcquireAsync(CounterKey(rule, caller, context, options.Value.OwnOrigins), rule, context.RequestAborted);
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

    internal static string CounterKey(RateLimitRuleDto rule, ICurrentUser caller, HttpContext? context, IReadOnlyCollection<string>? ownOrigins = null) =>
        $"{rule.Name}:{rule.Algorithm}:{(long)rule.Window.TotalSeconds}:{Partition(rule, caller, context, ownOrigins)}";

    private static string Partition(RateLimitRuleDto rule, ICurrentUser caller, HttpContext? context, IReadOnlyCollection<string>? ownOrigins) =>
        rule.Partition == RateLimitPartition.IpAddress && context is not null ? ClientIp(context)
        : rule.Partition == RateLimitPartition.Origin && context is not null ? OriginKey(context, ownOrigins)
        : caller.ApiKeyId is { } key ? $"key:{key}"
        : caller.UserId is { } user ? $"user:{user}"
        : caller.ClientId is { } client ? $"client:{caller.TenantId}:{client}"
        : context is null ? Ip(null) : ClientIp(context);

    // behind the BFF or an ingress the peer is the proxy: the forwarded client counts
    private static string ClientIp(HttpContext context) => Ip(RequestOrigin.ClientAddress(context));

    // the app's own origins (CMS pages, preview frames) count per client: all their visitors must not share one origin budget
    private static string OriginKey(HttpContext context, IReadOnlyCollection<string>? ownOrigins)
    {
        var origin = WidgetOrigin.Normalize(context.Request.Headers.Origin.ToString());
        return origin is not null && (ownOrigins?.Contains(origin) == true || IsRequestHost(context, origin))
            ? $"self:{ClientIp(context)}"
            : $"origin:{origin ?? "none"}";
    }

    // the host the visitor asked for, behind proxies too; ponytail: the port is not compared, RequestOrigin.Host has none
    private static bool IsRequestHost(HttpContext context, string origin) =>
        Uri.TryCreate(origin, UriKind.Absolute, out var uri) && uri.Scheme == RequestOrigin.Scheme(context) && uri.Host == RequestOrigin.Host(context);

    // an IPv6 caller usually holds a whole /64 (one subnet per line), so it counts as one: otherwise each of its addresses had the full budget.
    // An IPv4 address mapped into IPv6 counts as the IPv4 address
    internal static string Ip(IPAddress? address)
    {
        if (address is { IsIPv4MappedToIPv6: true })
        {
            address = address.MapToIPv4();
        }

        if (address is not { AddressFamily: AddressFamily.InterNetworkV6 })
        {
            return $"ip:{address}";
        }

        var bytes = address.GetAddressBytes();
        Array.Clear(bytes, 8, 8);
        return $"ip:{new IPAddress(bytes)}/64";
    }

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
