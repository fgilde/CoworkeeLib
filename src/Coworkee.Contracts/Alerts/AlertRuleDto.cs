namespace Coworkee.Contracts.Alerts;

/// <param name="LastMatched">How many rows matched at the last check (at most the cap of a run); for managers of alert rules only, as the error.</param>
/// <param name="Truncated">The last check reached the cap: more rows match than were looked at.</param>
/// <param name="LastError">Why the last check failed (the set or a field is gone, the owner may no longer read the set).</param>
/// <param name="Open">The open alerts of the rule.</param>
public sealed record AlertRuleDto(
    Guid Id,
    AlertRuleRequest Rule,
    Guid OwnerId,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LastRunAt,
    DateTimeOffset? NextRunAt,
    int? LastMatched,
    bool Truncated,
    string? LastError,
    int Open);
