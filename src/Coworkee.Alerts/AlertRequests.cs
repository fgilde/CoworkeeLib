using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Alerts;
using Coworkee.Contracts.DataFilters;
using Coworkee.Core.Results;

namespace Coworkee.Alerts;

/// <summary>The alert rules of the tenant with their open alerts and last check.</summary>
[RequiresPermission(AlertPermissions.View)]
public sealed record GetAlertRulesQuery : IQuery<Result<IReadOnlyList<AlertRuleDto>>>;

/// <summary>The entity sets rules may watch that the current user reads.</summary>
[RequiresPermission(AlertPermissions.Manage)]
public sealed record GetAlertSetsQuery : IQuery<Result<IReadOnlyList<string>>>;

/// <summary>The properties a rule on the set may name: those of the data filter editor the current user may read.</summary>
/// <param name="Paths">Deeper paths a stored rule names, listed too when the model has them.</param>
[RequiresPermission(AlertPermissions.Manage)]
[AiTool(Exclude = true)]
public sealed record GetAlertFieldsQuery(string EntitySet, IReadOnlyList<string>? Paths = null) : IQuery<Result<IReadOnlyList<DataFilterFieldDto>>>;

/// <summary>How many rows the rule finds now and the first of them, read with the current user's permissions.</summary>
[RequiresPermission(AlertPermissions.Manage)]
[AiTool(Exclude = true)]
public sealed record PreviewAlertRuleQuery(AlertRuleRequest Rule) : IQuery<Result<AlertPreviewDto>>;

/// <summary>Adds a rule; whoever saves a rule owns it: its rows are read with his permissions.</summary>
[RequiresPermission(AlertPermissions.Manage)]
[AiTool(Exclude = true)]
[NotWhileImpersonating]
public sealed record CreateAlertRuleCommand(AlertRuleRequest Rule) : ICommand<Result<Guid>>;

[RequiresPermission(AlertPermissions.Manage)]
[AiTool(Exclude = true)]
[NotWhileImpersonating]
public sealed record UpdateAlertRuleCommand(Guid Id, AlertRuleRequest Rule) : ICommand<Result>;

/// <summary>Deletes a rule with its open alerts and its history.</summary>
[RequiresPermission(AlertPermissions.Manage)]
public sealed record DeleteAlertRuleCommand(Guid Id) : ICommand<Result>;

/// <summary>Checks a rule now (as its owner), instead of at its next check.</summary>
[RequiresPermission(AlertPermissions.Manage)]
public sealed record RunAlertRuleCommand(Guid Id) : ICommand<Result>;

/// <summary>Open alerts (<paramref name="Open"/>) or the history, newest first, of the rows the current user reads.</summary>
[RequiresPermission(AlertPermissions.View)]
public sealed record GetAlertOccurrencesQuery(bool Open = true, Guid? RuleId = null, int Take = 200) : IQuery<Result<IReadOnlyList<AlertOccurrenceDto>>>;

/// <summary>Marks open alerts as seen; a Changed alert ends with it (the row may alert again at its next change). Alerts of rows the user does not read are left.</summary>
[RequiresPermission(AlertPermissions.View)]
public sealed record AcknowledgeAlertsCommand(IReadOnlyList<Guid> Ids) : ICommand<Result<int>>;
