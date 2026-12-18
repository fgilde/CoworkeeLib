using System.Collections.Concurrent;
using System.ComponentModel;
using Coworkee.Contracts.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;

namespace Coworkee.AspNetCore.RateLimiting;

/// <summary>The rules in force, read on every request; cache them.</summary>
public interface IRateLimitRuleSource
{
    ValueTask<RateLimitRuleSet> GetAsync(CancellationToken cancellationToken);
}

/// <summary>The built-in rules of the configuration; Coworkee.Settings replaces it with the stored rules.</summary>
internal sealed class ConfiguredRateLimitRules(IOptions<CoworkeeRateLimitOptions> options) : IRateLimitRuleSource
{
    private readonly RateLimitRuleSet _rules = new(options.Value.BuiltInRules());

    public ValueTask<RateLimitRuleSet> GetAsync(CancellationToken cancellationToken) => ValueTask.FromResult(_rules);
}

/// <summary>
/// Rules indexed for matching. A request passes every limit that matches it: the rules for all routes, and the rules of its route and policy. A route
/// rule without audience replaces the policy's baseline (the policy's audience rules still apply). Within a limit the caller gets the most generous rule
/// that applies to him: the baseline (no audience) and the rules of his roles and groups; anonymous callers the baseline only. Audience rules only raise
/// a limit: a limit without baseline limits nobody. Endpoints with <c>DisableRateLimiting</c> and health checks are never limited; rules for all routes
/// leave out SignalR hubs (long polling sends a request per message).
/// </summary>
[ImmutableObject(true)] // HybridCache hands out this instance instead of a copy per read
public sealed class RateLimitRuleSet
{
    // the name MapHealthChecks gives its endpoints (it adds no metadata): health and liveness probes never count, a strict rule must not fail them
    private const string HealthChecksDisplayName = "Health checks";

    // the probes of the template's MapDefaultEndpoints and a metrics scraper (often a middleware without endpoint): a strict rule must never fail them
    private static readonly PathString[] Probes = ["/health", "/alive", "/metrics"];

    private readonly RateLimitRuleDto[] _allRoutes;
    private readonly Dictionary<string, RateLimitRuleDto[]> _byPolicy;
    private readonly Dictionary<string, RateLimitRuleDto[]> _byRoute;
    // weak by endpoint: MVC builds its endpoints again when an entity set is added at runtime, and the ones before must not stay for this cache
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Endpoint, ConcurrentDictionary<string, IReadOnlyList<RateLimitRuleDto[]>>> _matches = new();
    private readonly ConcurrentDictionary<string, IReadOnlyList<RateLimitRuleDto[]>> _withoutEndpoint = new();

    private static readonly string[] StandardMethods =
        [HttpMethods.Get, HttpMethods.Post, HttpMethods.Put, HttpMethods.Patch, HttpMethods.Delete, HttpMethods.Head, HttpMethods.Options, HttpMethods.Connect, HttpMethods.Trace];

    public RateLimitRuleSet(IEnumerable<RateLimitRuleDto> rules)
    {
        Rules = [.. rules];
        var enabled = Rules.Where(r => r.Enabled).ToList();
        _allRoutes = [.. enabled.Where(r => r.Target == RateLimitTarget.AllRoutes)];
        _byPolicy = enabled.Where(r => r.Target == RateLimitTarget.Policy && r.Policy is not null)
            .GroupBy(r => r.Policy!, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.OrdinalIgnoreCase);
        _byRoute = enabled.Where(r => r.Target == RateLimitTarget.Route && r.Route is not null)
            .GroupBy(r => NormalizeRoute(r.Route!), StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>All rules, disabled ones included.</summary>
    public IReadOnlyList<RateLimitRuleDto> Rules { get; }

    public bool IsEmpty => _allRoutes.Length == 0 && _byPolicy.Count == 0 && _byRoute.Count == 0;

    /// <summary>The limits of a request to <paramref name="endpoint"/> (null when no endpoint matched), each a set of candidate rules; a null <paramref name="method"/> matches rules of any method.</summary>
    public IReadOnlyList<RateLimitRuleDto[]> Match(Endpoint? endpoint, string? method) =>
        // remembered per endpoint and standard method for the life of this set (it is replaced when the rules change); other methods are not, a client
        // could send any number of them
        method is null || Array.IndexOf(StandardMethods, method) >= 0
            ? (endpoint is null ? _withoutEndpoint : _matches.GetValue(endpoint, static _ => new()))
                .GetOrAdd(method ?? "", static (key, state) => state.Set.MatchUncached(state.Endpoint, key.Length == 0 ? null : key), (Set: this, Endpoint: endpoint))
            : MatchUncached(endpoint, method);

    private IReadOnlyList<RateLimitRuleDto[]> MatchUncached(Endpoint? endpoint, string? method) =>
        NeverLimited(endpoint)
            ? []
            : Match((endpoint as RouteEndpoint)?.RoutePattern.RawText, endpoint?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName, method,
                allRoutes: endpoint?.Metadata.GetMetadata<HubMetadata>() is null, endpoint?.Metadata.GetMetadata<AdditionalRateLimitPolicies>()?.Names);

    /// <inheritdoc cref="Match(Endpoint?, string?)"/>
    /// <param name="allRoutes">False leaves out the rules for all routes.</param>
    /// <param name="extraPolicies">Policies beyond <paramref name="policy"/>; each counts as a limit of its own.</param>
    public IReadOnlyList<RateLimitRuleDto[]> Match(string? route, string? policy, string? method, bool allRoutes = true, IReadOnlyList<string>? extraPolicies = null)
    {
        var limits = new List<RateLimitRuleDto[]>(2);
        if (allRoutes && _allRoutes.Length > 0)
        {
            limits.Add(_allRoutes);
        }

        RateLimitRuleDto[] own = route is not null && _byRoute.TryGetValue(NormalizeRoute(route), out var routeRules)
            ? [.. routeRules.Where(r => r.Method is null || method is null || string.Equals(r.Method, method, StringComparison.OrdinalIgnoreCase))]
            : [];
        var ofPolicy = policy is not null && _byPolicy.TryGetValue(policy, out var policyRules) ? policyRules : [];
        RateLimitRuleDto[] specific = own.Any(r => !r.HasAudience) ? [.. own, .. ofPolicy.Where(r => r.HasAudience)] : [.. own, .. ofPolicy];
        if (specific.Length > 0)
        {
            limits.Add(specific);
        }

        // each further policy of the endpoint is a limit of its own
        foreach (var extra in extraPolicies ?? [])
        {
            if (_byPolicy.TryGetValue(extra, out var extraRules))
            {
                limits.Add(extraRules);
            }
        }

        return limits;
    }

    /// <summary>
    /// The most generous of <paramref name="candidates"/> that applies to a caller with <paramref name="audience"/> (his role and group ids; null when
    /// anonymous); null (no limit) when the candidates have no baseline, as audience rules only raise a baseline.
    /// </summary>
    public static RateLimitRuleDto? MostGenerous(IReadOnlyCollection<RateLimitRuleDto> candidates, IReadOnlySet<Guid>? audience)
    {
        // a loop, not LINQ: runs on every limited request
        RateLimitRuleDto? best = null;
        var hasBaseline = false;
        foreach (var rule in candidates)
        {
            hasBaseline |= !rule.HasAudience;
            if ((!rule.HasAudience || (audience is not null && (rule.RoleIds.Any(audience.Contains) || rule.GroupIds.Any(audience.Contains))))
                && (best is null || rule.PermitLimit / rule.Window.TotalSeconds > best.PermitLimit / best.Window.TotalSeconds))
            {
                best = rule;
            }
        }

        return hasBaseline ? best : null;
    }

    /// <summary>"Account/Login" and "/Account/Login" are the same route.</summary>
    public static string NormalizeRoute(string route) => route.Trim().Trim('/');

    /// <summary>Health, liveness and metrics probes (<c>/health</c>, <c>/alive</c>, <c>/metrics</c> and the paths below them): never limited.</summary>
    public static bool IsProbe(PathString path) => Array.Exists(Probes, p => path.StartsWithSegments(p, StringComparison.OrdinalIgnoreCase));

    /// <summary>An endpoint no rule limits: <c>DisableRateLimiting</c>, health checks, probes.</summary>
    public static bool NeverLimited(Endpoint? endpoint) =>
        endpoint?.Metadata.GetMetadata<DisableRateLimitingAttribute>() is not null || endpoint?.DisplayName == HealthChecksDisplayName
        || (endpoint is RouteEndpoint { RoutePattern.RawText: { } route } && IsProbe("/" + NormalizeRoute(route)));
}
