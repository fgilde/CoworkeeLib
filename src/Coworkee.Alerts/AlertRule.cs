using Coworkee.Contracts.Alerts;
using Coworkee.Domain;

namespace Coworkee.Alerts;

/// <summary>Which rows of an entity set alert whom; checked as its owner (whoever saved it last), every recipient gets only rows he reads himself.</summary>
[Realtime(AlertPermissions.View)]
public sealed class AlertRule : AuditedEntity, IMultiTenant, IHasConcurrencyToken
{
    public Guid TenantId { get; set; }

    public required string Name { get; set; }

    public string? Description { get; set; }

    public required string EntitySet { get; set; }

    /// <summary>The rules of the query builder as JSON, null for every row.</summary>
    public string? Filter { get; set; }

    public AlertCondition Condition { get; set; }

    public string? DateField { get; set; }

    public string? EmptyField { get; set; }

    public TimeSpan? Period { get; set; }

    public decimal? Amount { get; set; }

    public AlertSeverity Severity { get; set; } = AlertSeverity.Warning;

    public int IntervalMinutes { get; set; } = 15;

    public List<Guid> RecipientUserIds { get; set; } = [];

    public List<string> RecipientRoles { get; set; } = [];

    public List<Guid> RecipientGroupIds { get; set; } = [];

    public string? LabelField { get; set; }

    public string? NotificationType { get; set; }

    public string? Link { get; set; }

    public string? Signal { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>Who saved the rule last: the rows are read with his permissions.</summary>
    public Guid OwnerId { get; set; }

    /// <summary>What the checks write (last and next check, rows found, error): a table of its own, so checks change neither the rule nor its audit stamps.</summary>
    public AlertRuleState State { get; set; } = null!;

    public uint Version { get; set; }

    /// <summary>Every field the rule reads: the filter's, the date, the empty field and the label; a recipient must read all of them.</summary>
    public IEnumerable<string> Fields() =>
        OData.DataFilters.EntityQueryRules.FieldsOf(Filter ?? string.Empty).Concat(new[] { DateField, EmptyField, LabelField }.OfType<string>()).Distinct(StringComparer.OrdinalIgnoreCase);

    // the amount without the zeros of the column's scale: the editor shows 25, not 25.0000
    public AlertRuleRequest ToRequest() => new(Name, EntitySet, Filter, Condition, DateField, EmptyField, Period, Amount is { } amount ? AlertRows.Trim(amount) : null, Severity, IntervalMinutes,
        RecipientUserIds, RecipientRoles, RecipientGroupIds, Description, LabelField, NotificationType, Link, Signal, IsActive);
}

/// <summary>
/// The checks of a rule: when it ran and runs next, what it found, why it failed. A concurrency token: a check that read the rule before someone saved it
/// again does not overwrite the new schedule (its save fails and the rule runs at the next minute).
/// </summary>
[Realtime(AlertPermissions.View)]
[NotAudited]
public sealed class AlertRuleState : IMultiTenant, IHasConcurrencyToken
{
    /// <summary>The rule's id.</summary>
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    public DateTimeOffset? LastRunAt { get; set; }

    public DateTimeOffset? NextRunAt { get; set; }

    public int LastMatched { get; set; }

    public bool Truncated { get; set; }

    public string? LastError { get; set; }

    /// <summary>Checks that failed in a row: the next one waits longer each time (up to a day).</summary>
    public int Failures { get; set; }

    public uint Version { get; set; }

    /// <summary>A failed check: why, and the next one after a growing pause.</summary>
    public void Failed(string error, int intervalMinutes, DateTimeOffset now)
    {
        (LastRunAt, LastError, Failures) = (now, error.Length > AlertLimits.Text ? error[..AlertLimits.Text] : error, Failures + 1);
        NextRunAt = now.AddMinutes(Math.Min(Math.Max(1, intervalMinutes) * Math.Pow(2, Math.Min(Failures, 10)), 1440));
    }
}
