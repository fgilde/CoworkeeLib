namespace Coworkee.Contracts.Alerts;

/// <summary>An alert rule as it is added or changed.</summary>
/// <param name="EntitySet">The registered OData set whose rows the rule watches ("Shipments").</param>
/// <param name="Filter">The rules of the query builder as JSON a row must pass (as data filters and webhook filters write them); null or empty takes every row.</param>
/// <param name="DateField">The date of <see cref="AlertCondition.Overdue"/> and <see cref="AlertCondition.Stale"/>, the watched field of <see cref="AlertCondition.Changed"/>; an own property of the set.</param>
/// <param name="EmptyField">With <see cref="AlertCondition.Overdue"/>: the row is overdue only while this own property is empty (null).</param>
/// <param name="Period">Overdue: the grace after the date; Stale: how old the date may get; Changed: how far a date may move before it alerts.</param>
/// <param name="Amount">Changed: how far a number may change before it alerts.</param>
/// <param name="IntervalMinutes">How often the rule is checked (not for <see cref="AlertCondition.Changed"/>, which follows the signals).</param>
/// <param name="LabelField">An own property that names a row in alerts and notifications ("Number"); null takes a property called Name, Title, Number, Code and the like.</param>
/// <param name="NotificationType">The notification type the recipients get (preferences, mail); null is "alert".</param>
/// <param name="Link">Where a notification leads, "{id}" stands for the row's id ("/shipments/{id}"); null leads to the alerts page.</param>
/// <param name="Signal">A name handed on with the AlertRaised and AlertCleared events, e.g. the signal a workflow waits for.</param>
public sealed record AlertRuleRequest(
    string Name,
    string EntitySet,
    string? Filter = null,
    AlertCondition Condition = AlertCondition.None,
    string? DateField = null,
    string? EmptyField = null,
    TimeSpan? Period = null,
    decimal? Amount = null,
    AlertSeverity Severity = AlertSeverity.Warning,
    int IntervalMinutes = 15,
    IReadOnlyList<Guid>? RecipientUserIds = null,
    IReadOnlyList<string>? RecipientRoles = null,
    IReadOnlyList<Guid>? RecipientGroupIds = null,
    string? Description = null,
    string? LabelField = null,
    string? NotificationType = null,
    string? Link = null,
    string? Signal = null,
    bool IsActive = true);
