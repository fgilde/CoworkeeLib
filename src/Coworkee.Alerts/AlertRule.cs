using Coworkee.Contracts.Alerts;
using Coworkee.Domain;

namespace Coworkee.Alerts;

/// <summary>Which rows of an entity set alert whom; checked as its owner (whoever saved it last), every recipient gets only rows he reads himself.</summary>
[Realtime(AlertPermissions.View)]
public sealed class AlertRule : AuditedEntity, IMultiTenant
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

    public DateTimeOffset? LastRunAt { get; set; }

    public DateTimeOffset? NextRunAt { get; set; }

    public int LastMatched { get; set; }

    public bool Truncated { get; set; }

    public string? LastError { get; set; }

    /// <summary>Every field the rule reads: the filter's, the date, the empty field and the label; a recipient must read all of them.</summary>
    public IEnumerable<string> Fields() =>
        OData.DataFilters.EntityQueryRules.FieldsOf(Filter ?? string.Empty).Concat(new[] { DateField, EmptyField, LabelField }.OfType<string>()).Distinct(StringComparer.OrdinalIgnoreCase);

    public AlertRuleRequest ToRequest() => new(Name, EntitySet, Filter, Condition, DateField, EmptyField, Period, Amount, Severity, IntervalMinutes,
        RecipientUserIds, RecipientRoles, RecipientGroupIds, Description, LabelField, NotificationType, Link, Signal, IsActive);
}
