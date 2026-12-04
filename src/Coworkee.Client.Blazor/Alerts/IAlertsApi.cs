using Coworkee.Contracts.Alerts;
using Coworkee.Contracts.DataFilters;

namespace Coworkee.Client.Blazor.Alerts;

public interface IAlertsApi
{
    Task<IReadOnlyList<AlertRuleDto>> GetRulesAsync(CancellationToken cancellationToken = default);

    /// <summary>The entity sets rules may watch that the current user reads.</summary>
    Task<IReadOnlyList<string>> GetSetsAsync(CancellationToken cancellationToken = default);

    /// <summary>The properties a rule on the set may name: those the current user reads.</summary>
    Task<IReadOnlyList<DataFilterFieldDto>> GetFieldsAsync(string entitySet, IReadOnlyCollection<string>? paths = null, CancellationToken cancellationToken = default);

    /// <summary>How many rows the rule finds now and the first of them, read with the current user's permissions.</summary>
    Task<AlertPreviewDto> PreviewAsync(AlertRuleRequest rule, CancellationToken cancellationToken = default);

    Task<Guid> CreateAsync(AlertRuleRequest rule, CancellationToken cancellationToken = default);

    Task UpdateAsync(Guid id, AlertRuleRequest rule, CancellationToken cancellationToken = default);

    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Checks the rule now instead of at its next check.</summary>
    Task RunAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Open alerts, or the history (<paramref name="open"/> false), newest first.</summary>
    Task<IReadOnlyList<AlertOccurrenceDto>> GetOccurrencesAsync(bool open = true, Guid? ruleId = null, int take = 200, CancellationToken cancellationToken = default);

    /// <summary>Marks alerts as seen; returns how many it marked (alerts of rows the user does not read are left).</summary>
    Task<int> AcknowledgeAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken = default);
}
