namespace Coworkee.Contracts.Alerts;

/// <summary>A row that alerted: open until the condition no longer holds (a Changed alert until it is acknowledged), then history.</summary>
/// <param name="Value">The date that is overdue or stale, the new value of a change.</param>
/// <param name="Previous">The value before a change.</param>
public sealed record AlertOccurrenceDto(
    Guid Id,
    Guid RuleId,
    string RuleName,
    AlertSeverity Severity,
    AlertCondition Condition,
    string EntitySet,
    Guid EntityId,
    string? Label,
    string? Field,
    string? Value,
    string? Previous,
    DateTimeOffset RaisedAt,
    DateTimeOffset? ClearedAt,
    Guid? AcknowledgedBy,
    DateTimeOffset? AcknowledgedAt);
