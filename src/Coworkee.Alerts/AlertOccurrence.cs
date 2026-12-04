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

    /// <summary>The fields of the row it was raised with: whoever learns of it must read all of them (the rule may have changed since).</summary>
    public List<string> Fields { get; set; } = [];

    public DateTimeOffset RaisedAt { get; set; }

    /// <summary>When it was raised or a later change of a Changed rule updated it; a quiet Changed alert ends after AlertOptions.ChangedClearAfter.</summary>
    public DateTimeOffset LastChangeAt { get; set; }

    public DateTimeOffset? ClearedAt { get; set; }

    public Guid? AcknowledgedBy { get; set; }

    public DateTimeOffset? AcknowledgedAt { get; set; }

    public static AlertOccurrence Raise(AlertRule rule, AlertMatch match, IReadOnlyList<string> fields, DateTimeOffset now)
    {
        var occurrence = new AlertOccurrence
        {
            TenantId = rule.TenantId, RuleId = rule.Id, EntitySet = rule.EntitySet, EntityId = match.Id, Label = Cut(match.Label), Value = Cut(match.Value),
            Previous = Cut(match.Previous), Fields = [.. fields], RaisedAt = now, LastChangeAt = now,
        };
        occurrence.Raise(new AlertRaised(occurrence.Id, rule.Id, rule.Name, rule.Severity, rule.EntitySet, match.Id, occurrence.Label, occurrence.Value, occurrence.Previous,
            rule.Signal, now, occurrence.Fields));
        return occurrence;
    }

    /// <summary>A later change of a still open Changed alert: it shows the newest value, nobody is told again.</summary>
    public void Changed(string? value, DateTimeOffset now) => (Value, LastChangeAt) = (Cut(value), now);

    public void Clear(AlertRule rule, DateTimeOffset now)
    {
        ClearedAt = now;
        Raise(new AlertCleared(Id, rule.Id, rule.Name, EntitySet, EntityId, Label, rule.Signal, now, Fields));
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
