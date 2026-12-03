using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.DataFilters;
using Coworkee.Contracts.Webhooks;
using Coworkee.Core.Results;

namespace Coworkee.Webhooks;

/// <summary>The properties a webhook filter on the set may name: those of the data filter editor the current user may read.</summary>
/// <param name="Paths">Deeper paths a stored filter names, listed too when the model has them.</param>
[RequiresPermission(WebhookPermissions.Manage)]
[AiTool(Exclude = true)]
public sealed record GetWebhookFilterFieldsQuery(string EntitySet, IReadOnlyList<string>? Paths = null) : IQuery<Result<IReadOnlyList<DataFilterFieldDto>>>;
