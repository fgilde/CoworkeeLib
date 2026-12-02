using Coworkee.Contracts.RateLimiting;
using Coworkee.Domain;

namespace Coworkee.Settings.RateLimits;

/// <summary>A rate limit rule an administrator stored: an own rule, or the changed values of a built-in one (<see cref="BuiltIn"/>). Global, for every tenant.</summary>
[Realtime(RateLimitPermissions.Manage)]
public sealed class RateLimit : AuditedEntity
{
    /// <summary>The built-in rule (policy name or <c>global</c>) whose values this row replaces; null for an own rule.</summary>
    public string? BuiltIn { get; set; }

    public RateLimitTarget Target { get; set; }

    public string? Policy { get; set; }

    public string? Route { get; set; }

    public string? Method { get; set; }

    public int PermitLimit { get; set; }

    public TimeSpan Window { get; set; }

    public RateLimitAlgorithm Algorithm { get; set; }

    public RateLimitPartition Partition { get; set; }

    public List<Guid> RoleIds { get; set; } = [];

    public List<Guid> GroupIds { get; set; } = [];

    public bool Enabled { get; set; } = true;

    public string? Note { get; set; }

    public RateLimitRuleDto ToDto() =>
        new(Id, BuiltIn, RateLimitRuleSource.Rule, Target, Policy, Route, Method, PermitLimit, Window, Algorithm, Partition, [.. RoleIds], [.. GroupIds], Enabled, Note);

    public void Apply(RateLimitRuleRequest request)
    {
        PermitLimit = request.PermitLimit;
        Window = request.Window;
        Algorithm = request.Algorithm;
        Partition = request.Partition;
        Enabled = request.Enabled;
        Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
        if (BuiltIn is not null)
        {
            // a built-in rule keeps its target and stays the baseline
            return;
        }

        Target = request.Target;
        Policy = request.Target == RateLimitTarget.Policy ? request.Policy?.Trim() : null;
        Route = request.Target == RateLimitTarget.Route ? request.Route?.Trim() : null;
        Method = request.Target == RateLimitTarget.Route && !string.IsNullOrWhiteSpace(request.Method) ? request.Method.Trim().ToUpperInvariant() : null;
        RoleIds = [.. request.RoleIds?.Distinct() ?? []];
        GroupIds = [.. request.GroupIds?.Distinct() ?? []];
    }
}
