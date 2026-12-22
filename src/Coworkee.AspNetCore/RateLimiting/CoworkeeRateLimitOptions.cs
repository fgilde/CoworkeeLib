using Coworkee.Contracts.RateLimiting;

namespace Coworkee.AspNetCore.RateLimiting;

/// <summary>
/// The built-in rules: fixed window limits per caller (API key, user, service client, else IP address). Section <see cref="Section"/>. Administrators change
/// them and add rules at runtime (Coworkee.Settings stores them); without that module these are the rules.
/// </summary>
public sealed class CoworkeeRateLimitOptions
{
    public const string Section = "Coworkee:RateLimiting";

    /// <summary>The sign-in, registration and password pages of the auth server.</summary>
    public const string Auth = "auth";

    /// <summary>Assistant chat, tools and MCP.</summary>
    public const string Ai = "ai";

    /// <summary>Dynamic client registration of the auth server (<c>/connect/register</c>), per client IP address.</summary>
    public const string ClientRegistration = "clientRegistration";

    /// <summary>Creating API keys.</summary>
    public const string ApiKeys = "apiKeys";

    /// <summary>Anonymous links with a token: temporary file and attachment links, export downloads (per IP address).</summary>
    public const string Tokens = "tokens";

    /// <summary>Not applied by the built-in modules; for application endpoints that take files.</summary>
    public const string Upload = "upload";

    /// <summary>Anonymous widget endpoints, per client IP address.</summary>
    public const string Widgets = "widgets";

    /// <summary>Anonymous widget endpoints, per page origin (<see cref="RateLimitPartition.Origin"/>).</summary>
    public const string WidgetsOrigin = "widgetsOrigin";

    /// <summary>The name of the built-in rule <see cref="Global"/>.</summary>
    public const string GlobalRule = "global";

    /// <summary>The default of <see cref="MaxMemoryCounters"/>.</summary>
    public const int DefaultMaxMemoryCounters = 100_000;

    public bool Enabled { get; set; } = true;

    /// <summary>
    /// How many callers and rules the in-memory counters (no Redis, or while Redis does not answer) count at once; requests of further callers pass
    /// uncounted until windows end, so many changing IP addresses cannot fill the memory.
    /// </summary>
    public int MaxMemoryCounters { get; set; } = DefaultMaxMemoryCounters;

    /// <summary>
    /// Normalized origins of the app itself (public URL, app origins): requests from them count per client address under <see cref="RateLimitPartition.Origin"/>,
    /// as does the request's own origin. Filled by the widget host.
    /// </summary>
    public List<string> OwnOrigins { get; set; } = [];

    /// <summary>A limit for every request; off unless configured.</summary>
    public RateLimitRule? Global { get; set; }

    /// <summary>Named policies for <see cref="RateLimitingEndpointExtensions.RequireCoworkeeRateLimit{TBuilder}"/>; configuration adds policies or changes these.</summary>
    public Dictionary<string, RateLimitRule> Policies { get; set; } = new(StringComparer.OrdinalIgnoreCase)
    {
        [Auth] = new() { PermitLimit = 60 },
        [Ai] = new() { PermitLimit = 30 },
        [ApiKeys] = new() { PermitLimit = 10 },
        [ClientRegistration] = new() { PermitLimit = 20, Partition = RateLimitPartition.IpAddress },
        [Upload] = new() { PermitLimit = 120 },
        [Tokens] = new() { PermitLimit = 120 },
        [Widgets] = new() { PermitLimit = 60, Partition = RateLimitPartition.IpAddress },
        [WidgetsOrigin] = new() { PermitLimit = 600, Partition = RateLimitPartition.Origin },
    };

    /// <summary>The policies and <see cref="Global"/> as rules; <see cref="RateLimitRuleSource.Configured"/> where the configuration changed the library's values.</summary>
    public IEnumerable<RateLimitRuleDto> BuiltInRules()
    {
        var defaults = new CoworkeeRateLimitOptions().Policies;
        foreach (var (name, rule) in Policies)
        {
            var source = defaults.TryGetValue(name, out var original) && original.PermitLimit == rule.PermitLimit && original.Window == rule.Window && original.Partition == rule.Partition
                ? RateLimitRuleSource.BuiltIn
                : RateLimitRuleSource.Configured;
            yield return BuiltIn(name, source, RateLimitTarget.Policy, name, rule);
        }

        if (Global is { } global)
        {
            yield return BuiltIn(GlobalRule, RateLimitRuleSource.Configured, RateLimitTarget.AllRoutes, null, global);
        }
    }

    private static RateLimitRuleDto BuiltIn(string name, RateLimitRuleSource source, RateLimitTarget target, string? policy, RateLimitRule rule) =>
        new(null, name, source, target, policy, null, null, rule.PermitLimit, rule.Window, RateLimitAlgorithm.FixedWindow, rule.Partition, [], [], true, null);
}
