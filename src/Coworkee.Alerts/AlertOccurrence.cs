using Coworkee.Contracts.Alerts;
using Coworkee.Domain;

namespace Coworkee.Alerts;

/// <summary>
/// A row that alerted for a rule. One open occurrence per rule and row (a unique index): the row alerts once and again only after it cleared. Raising and
/// clearing publish <see cref="AlertRaised"/> and <see cref="AlertCleared"/> through the outbox.
/// </summary>
[Realtime(AlertPermissions.View)]
public sealed class AlertOccurrence : AggregateRoot, IMultiTenant
{
    public Guid TenantId { get; set; }

    public Guid RuleId { get; set; }

    public required string EntitySet { get; set; }

    public Guid EntityId { get; set; }

    public string? Label { get; set; }

    public string? Value { get; set; }

    public string? Previous { get; set; }

    public DateTimeOffset RaisedAt { get; set; }

    public DateTimeOffset? ClearedAt { get; set; }

    public Guid? AcknowledgedBy { get; set; }

    public DateTimeOffset? AcknowledgedAt { get; set; }

    public static AlertOccurrence Raise(AlertRule rule, AlertMatch match, DateTimeOffset now)
    {
        var occurrence = new AlertOccurrence
        {
            TenantId = rule.TenantId, RuleId = rule.Id, EntitySet = rule.EntitySet, EntityId = match.Id, Label = Cut(match.Label), Value = Cut(match.Value),
            Previous = Cut(match.Previous), RaisedAt = now,
        };
        occurrence.Raise(new AlertRaised(occurrence.Id, rule.Id, rule.Name, rule.Severity, rule.EntitySet, match.Id, occurrence.Label, occurrence.Value, occurrence.Previous, rule.Signal, now));
        return occurrence;
    }

    public void Clear(AlertRule rule, DateTimeOffset now)
    {
        ClearedAt = now;
        Raise(new AlertCleared(Id, rule.Id, rule.Name, rule.EntitySet, EntityId, Label, rule.Signal, now));
    }

    private static string? Cut(string? text) => text is { Length: > AlertLimits.Text } ? text[..AlertLimits.Text] : text;
}

/// <summary>A row a check found, with the texts its alert shows.</summary>
public sealed record AlertMatch(Guid Id, string? Label, string? Value, string? Previous = null);

internal static class AlertLimits
{
    public const int Name = 200;
    public const int Text = 500;
    public const int Field = 200;
    public const int Filter = 20_000;
}
