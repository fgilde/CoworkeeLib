using Coworkee.Contracts.Alerts;
using Coworkee.Domain;

namespace Coworkee.Alerts;

/// <summary>
/// A row started to alert. Handlers (<c>IDomainEventHandler&lt;AlertRaised&gt;</c>) run after the commit through the outbox; with Coworkee.Webhooks it is
/// the webhook event "alert.raised" for endpoints whose owner reads the row (without label and values when he may not read every field of the rule).
/// <see cref="EntityType"/> is the entity set.
/// </summary>
/// <param name="Fields">The fields of the row the alert was raised with (the rule's filter, date, empty field and label); label and values show some of them.</param>
/// <param name="Signal">The rule's signal name, e.g. for a workflow that waits for it.</param>
public sealed record AlertRaised(
    Guid OccurrenceId, Guid RuleId, string RuleName, AlertSeverity Severity, string EntityType, Guid EntityId, string? Label, string? Value, string? Previous, string? Signal,
    DateTimeOffset RaisedAt, IReadOnlyList<string> Fields) : IEntityRowEvent
{
    public bool WhenRowIsGone => false;

    public IEntityRowEvent WithoutFieldValues() => this with { Label = null, Value = null, Previous = null };
}

/// <summary>
/// An open alert ended: the row no longer matches (or is gone), a Changed alert was acknowledged or stayed quiet long enough. Webhook event
/// "alert.cleared", also when the row was deleted (then without its label). <see cref="EntityType"/> is the set the alert was raised on.
/// </summary>
public sealed record AlertCleared(
    Guid OccurrenceId, Guid RuleId, string RuleName, string EntityType, Guid EntityId, string? Label, string? Signal, DateTimeOffset ClearedAt,
    IReadOnlyList<string> Fields) : IEntityRowEvent
{
    public bool WhenRowIsGone => true;

    public IEntityRowEvent WithoutFieldValues() => this with { Label = null };
}
