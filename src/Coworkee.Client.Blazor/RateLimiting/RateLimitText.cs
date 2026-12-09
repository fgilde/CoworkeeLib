using System.Globalization;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.RateLimiting;
using MudBlazor;

namespace Coworkee.Client.Blazor.RateLimiting;

/// <summary>How the rate limit pages show rules: "60/min · per caller" chips, source badges, method colours, and the baseline check of the server's validator.</summary>
public static class RateLimitText
{
    /// <summary>"s", "min", "h", "d" for one unit, else "10 s", "2 h" (SI units, the same in every language).</summary>
    public static string Window(TimeSpan window)
    {
        var seconds = (long)window.TotalSeconds;
        var (size, unit) = seconds % 86400 == 0 ? (seconds / 86400, "d") : seconds % 3600 == 0 ? (seconds / 3600, "h") : seconds % 60 == 0 ? (seconds / 60, "min") : (seconds, "s");
        return size == 1 ? unit : string.Create(CultureInfo.CurrentCulture, $"{size} {unit}");
    }

    /// <summary>A route cut after each slash ("/api/", "v1/", "files"), so it wraps at segment boundaries (a <c>&lt;wbr&gt;</c> after each part).</summary>
    public static IEnumerable<string> Segments(string route)
    {
        var start = 0;
        for (var slash = route.IndexOf('/'); slash >= 0; slash = route.IndexOf('/', start))
        {
            yield return route[start..(slash + 1)];
            start = slash + 1;
        }

        if (start < route.Length)
        {
            yield return route[start..];
        }
    }

    public static string Limit(RateLimitRuleDto rule) => Limit(rule.PermitLimit, rule.Window);

    public static string Limit(int permits, TimeSpan window) => string.Create(CultureInfo.CurrentCulture, $"{permits:N0}/{Window(window)}");

    public static string Partition(RateLimitPartition partition, CoworkeeLocalizer l) => partition switch
    {
        RateLimitPartition.IpAddress => l["per IP address"],
        RateLimitPartition.Origin => l["per origin"],
        _ => l["per caller"],
    };

    /// <summary>"60/min · per caller".</summary>
    public static string Chip(RateLimitRuleDto rule, CoworkeeLocalizer l) => $"{Limit(rule)} · {Partition(rule.Partition, l)}";

    public static string Algorithm(RateLimitAlgorithm algorithm, CoworkeeLocalizer l) => algorithm == RateLimitAlgorithm.SlidingWindow ? l["Sliding window"] : l["Fixed window"];

    public static string Target(RateLimitRuleDto rule, CoworkeeLocalizer l) => rule.Target switch
    {
        RateLimitTarget.AllRoutes => l["All API routes"],
        RateLimitTarget.Policy => l["Policy {0}", rule.Policy ?? string.Empty],
        _ => $"{rule.Method ?? l["Any method"]} {rule.Route}",
    };

    public static (string Text, Color Color) Source(RateLimitRuleDto rule, CoworkeeLocalizer l) => rule.Source switch
    {
        RateLimitRuleSource.BuiltIn => (l["Built-in"], Color.Default),
        RateLimitRuleSource.Configured => (l["Configured"], Color.Info),
        RateLimitRuleSource.Orphaned => (l["Orphaned"], Color.Error),
        _ when rule.BuiltIn is not null => (l["Built-in, changed"], Color.Warning),
        _ => (l["Custom"], Color.Primary),
    };

    public static Color MethodColor(string? method) => method switch
    {
        "GET" => Color.Success,
        "POST" => Color.Info,
        "PUT" or "PATCH" => Color.Warning,
        "DELETE" => Color.Error,
        _ => Color.Default,
    };

    /// <summary>A new rule for a route, starting from the limit it has now (else 60 per minute).</summary>
    public static RateLimitRuleRequest NewRule(string route, string? method, RateLimitRouteDto? known) =>
        known?.Effective.FirstOrDefault(e => e.Target != RateLimitTarget.AllRoutes) is { } now
            ? new(RateLimitTarget.Route, null, route, method, now.PermitLimit, now.Window, now.Algorithm, now.Partition)
            : new(RateLimitTarget.Route, null, route, method, 60, TimeSpan.FromMinutes(1));

    /// <summary>The catalogue entry of a logged request: its route and method, else the route's entry for every method.</summary>
    public static RateLimitRouteDto? Find(IReadOnlyDictionary<string, RateLimitRouteDto> catalogue, string route, string? method) =>
        catalogue.GetValueOrDefault(Key(route, method)) ?? catalogue.GetValueOrDefault(Key(route, null));

    public static string Key(string route, string? method) => $"{method ?? "*"} {Normalize(route)}";

    public static string Normalize(string route) => route.Trim().Trim('/');

    /// <summary>
    /// The server's rule (RateLimitBaseline): an audience rule only raises a limit, so its target needs an enabled rule without audience: for all routes, the
    /// policy, or the route (all its methods or the rule's) or the policy of one of the route's endpoints.
    /// </summary>
    public static bool HasBaseline(RateLimitTarget target, string? policy, string? route, string? method, IEnumerable<RateLimitRuleDto> rules,
        IEnumerable<RateLimitRouteDto> routes, Guid? self = null)
    {
        var baselines = rules.Where(r => r.Enabled && !r.HasAudience && r.Source != RateLimitRuleSource.Orphaned && (self is null || r.Id != self)).ToList();
        return target switch
        {
            RateLimitTarget.AllRoutes => baselines.Any(b => b.Target == RateLimitTarget.AllRoutes),
            RateLimitTarget.Policy => baselines.Any(b => b.Target == RateLimitTarget.Policy && Same(b.Policy, policy)),
            _ => route is not null && (baselines.Any(b => b.Target == RateLimitTarget.Route && Same(Normalize(b.Route ?? string.Empty), Normalize(route))
                    && (b.Method is null || Same(b.Method, method)))
                || routes.Where(r => Same(Normalize(r.Route), Normalize(route)) && (string.IsNullOrEmpty(method) || r.Method is null || Same(r.Method, method)))
                    .Any(r => r.Policy is not null && baselines.Any(b => b.Target == RateLimitTarget.Policy && Same(b.Policy, r.Policy)))),
        };
    }

    /// <summary>An enabled audience rule whose target lost its baseline (removed or disabled): it limits nobody.</summary>
    public static bool WithoutEffect(RateLimitRuleDto rule, IReadOnlyList<RateLimitRuleDto> rules, IReadOnlyList<RateLimitRouteDto> routes) =>
        rule.Enabled && rule.HasAudience && rule.Source != RateLimitRuleSource.Orphaned
        && !HasBaseline(rule.Target, rule.Policy, rule.Route, rule.Method, rules, routes, rule.Id);

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
