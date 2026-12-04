using Coworkee.Contracts.Alerts;
using Coworkee.Domain;

namespace Coworkee.Alerts;

/// <summary>
/// A row started to alert. Handlers (<c>IDomainEventHandler&lt;AlertRaised&gt;</c>) run after the commit through the outbox; with Coworkee.Webhooks it is
/// the webhook event "alert.raised" for endpoints whose owner reads the row. <see cref="EntityType"/> is the entity set.
/// </summary>
/// <param name="Signal">The rule's signal name, e.g. for a workflow that waits for it.</param>
public sealed record AlertRaised(
    Guid OccurrenceId, Guid RuleId, string RuleName, AlertSeverity Severity, string EntityType, Guid EntityId, string? Label, string? Value, string? Previous, string? Signal,
    DateTimeOffset RaisedAt) : IDomainEvent;

/// <summary>An open alert ended: the row no longer matches, or a Changed alert was acknowledged. Webhook event "alert.cleared".</summary>
public sealed record AlertCleared(
    Guid OccurrenceId, Guid RuleId, string RuleName, string EntityType, Guid EntityId, string? Label, string? Signal, DateTimeOffset ClearedAt) : IDomainEvent;
