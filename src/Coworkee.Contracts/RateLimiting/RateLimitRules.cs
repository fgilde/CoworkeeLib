using System.Text.Json.Serialization;

namespace Coworkee.Contracts.RateLimiting;

/// <summary>What a rule limits.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<RateLimitTarget>))] // by name also in the audit log and stored versions
public enum RateLimitTarget
{
    /// <summary>Every request, on top of the route's own limit; not the SignalR hubs.</summary>
    AllRoutes,

    /// <summary>The endpoints of a named policy (<c>RequireCoworkeeRateLimit</c>).</summary>
    Policy,

    /// <summary>One route pattern, optionally one method; a rule without audience replaces the baseline of the route's policy.</summary>
    Route,
}

[JsonConverter(typeof(JsonStringEnumConverter<RateLimitAlgorithm>))] // by name also in the audit log and stored versions
public enum RateLimitAlgorithm
{
    /// <summary>The permits renew all at once, one window after the first request.</summary>
    FixedWindow,

    /// <summary>The window slides: the previous window's requests count by the share of it still inside (two-window approximation), so no burst at the edge.</summary>
    SlidingWindow,
}

/// <summary>Whose budget a request uses.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<RateLimitPartition>))] // by name also in the audit log and stored versions
public enum RateLimitPartition
{
    /// <summary>The API key, else the signed-in user, else the service client, else the IP address.</summary>
    Caller,

    /// <summary>The IP address, also for signed-in callers.</summary>
    IpAddress,

    /// <summary>The page origin of the request (<c>Origin</c> header), for anonymous widgets embedded in other sites; the app's own origins count per IP address.</summary>
    Origin,
}

[JsonConverter(typeof(JsonStringEnumConverter<RateLimitRuleSource>))] // by name also in the audit log and stored versions
public enum RateLimitRuleSource
{
    /// <summary>A built-in rule with the library's values.</summary>
    BuiltIn,

    /// <summary>A built-in rule with values from the configuration (<c>Coworkee:RateLimiting</c>).</summary>
    Configured,

    /// <summary>Stored by an administrator: an own rule, or a built-in one changed (then <see cref="RateLimitRuleDto.BuiltIn"/> is set).</summary>
    Rule,

    /// <summary>A changed built-in rule the configuration no longer has (a removed policy, <c>Global</c> unset): not applied; delete it.</summary>
    Orphaned,
}

/// <param name="Policy">The policy of <see cref="RateLimitTarget.Policy"/>.</param>
/// <param name="Route">The route pattern of <see cref="RateLimitTarget.Route"/> as the route catalogue lists it, e.g. <c>/api/v1/files/{id:guid}</c>.</param>
/// <param name="Method">Limits a route rule to one HTTP method; null for all.</param>
/// <param name="RoleIds">With <paramref name="GroupIds"/> the audience: the rule applies to users with one of the roles or in one of the groups or their sub-groups.
/// Without audience it is the baseline for everyone. The most generous rule a caller gets wins; anonymous callers get the baseline only. An audience rule
/// raises a baseline, so its target needs one (a rule without audience for all routes, the policy, or the route or its policy).</param>
public sealed record RateLimitRuleRequest(
    RateLimitTarget Target,
    string? Policy,
    string? Route,
    string? Method,
    int PermitLimit,
    TimeSpan Window,
    RateLimitAlgorithm Algorithm = RateLimitAlgorithm.FixedWindow,
    RateLimitPartition Partition = RateLimitPartition.Caller,
    IReadOnlyList<Guid>? RoleIds = null,
    IReadOnlyList<Guid>? GroupIds = null,
    bool Enabled = true,
    string? Note = null)
{
    public const int RouteLength = 400;
    public const int PolicyLength = 100;
    public const int MethodLength = 10;
    public const int NoteLength = 500;
    public const int MaxPermitLimit = 1_000_000;
    public const int MaxAudience = 100;
    public static readonly TimeSpan MinWindow = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan MaxWindow = TimeSpan.FromDays(1);
}

/// <param name="Id">Null for a built-in rule nobody changed.</param>
/// <param name="BuiltIn">The built-in rule (a policy name, or <c>global</c>) this is or changes; null for an own rule.</param>
public sealed record RateLimitRuleDto(
    Guid? Id,
    string? BuiltIn,
    RateLimitRuleSource Source,
    RateLimitTarget Target,
    string? Policy,
    string? Route,
    string? Method,
    int PermitLimit,
    TimeSpan Window,
    RateLimitAlgorithm Algorithm,
    RateLimitPartition Partition,
    IReadOnlyList<Guid> RoleIds,
    IReadOnlyList<Guid> GroupIds,
    bool Enabled,
    string? Note)
{
    public bool HasAudience => RoleIds.Count > 0 || GroupIds.Count > 0;

    /// <summary>The rule's name in the <c>RateLimit</c> headers and its counters.</summary>
    public string Name => BuiltIn ?? Id?.ToString("N") ?? "rule";
}

/// <param name="Route">The route pattern.</param>
/// <param name="Method">Null when the endpoint takes every method.</param>
/// <param name="Tag">The first OpenAPI tag (the module, e.g. "Files").</param>
/// <param name="Policy">The named policy of the endpoint.</param>
/// <param name="Disabled">Never limited: the endpoint opts out (<c>DisableRateLimiting</c>), or it is a health check or a probe (<c>/health</c>, <c>/alive</c>, <c>/metrics</c>).</param>
/// <param name="Rules">Every enabled rule that applies to the route, audience rules included.</param>
/// <param name="Effective">What a caller without audience gets: per limit (all routes, the route's own or its policy's) the most generous baseline.</param>
public sealed record RateLimitRouteDto(
    string Route, string? Method, string? Tag, string? Policy, bool Disabled, IReadOnlyList<RateLimitRuleDto> Rules, IReadOnlyList<RateLimitRuleDto> Effective);

/// <param name="Enabled">False when <c>Coworkee:RateLimiting:Enabled</c> is off: the rules are kept, but no request is limited.</param>
/// <param name="CountersFull">The in-memory counters of the instance that answered hold <c>MaxMemoryCounters</c> callers: requests of new callers pass
/// uncounted until windows end.</param>
public sealed record RateLimitingStatusDto(bool Enabled, bool CountersFull = false);
