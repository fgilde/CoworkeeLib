using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Webhooks;
using Coworkee.Core.Results;

namespace Coworkee.Webhooks;

/// <summary>One delivery of the tenant, e.g. the test delivery the endpoint dialog follows.</summary>
[RequiresPermission(WebhookPermissions.Manage)]
[AiTool(Exclude = true)]
public sealed record GetWebhookDeliveryQuery(Guid Id) : IQuery<Result<WebhookDeliveryDto>>;
