using System.Text.Json.Serialization;

namespace Coworkee.Contracts.Alerts;

/// <summary>What besides the rules of the query builder makes a row alert.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<AlertCondition>))]
public enum AlertCondition
{
    /// <summary>Every row that passes the rules.</summary>
    None,

    /// <summary>A date (<see cref="AlertRuleRequest.DateField"/>) lies more than <see cref="AlertRuleRequest.Period"/> in the past, optionally while another field (<see cref="AlertRuleRequest.EmptyField"/>) is still empty: an arrival overdue without an actual arrival.</summary>
    Overdue,

    /// <summary>A date (<see cref="AlertRuleRequest.DateField"/>, e.g. the last update) is older than <see cref="AlertRuleRequest.Period"/>: nothing happened for that long.</summary>
    Stale,

    /// <summary>A field (<see cref="AlertRuleRequest.DateField"/>) changed by more than <see cref="AlertRuleRequest.Period"/> (dates) or <see cref="AlertRuleRequest.Amount"/> (numbers); fed by IAlertSignals.</summary>
    Changed,
}
