namespace Coworkee.Contracts.Webhooks;

/// <param name="Filters">Webhooks may have filters (WebhookOptions.Filters or its setting).</param>
/// <param name="Settings">The app offers the webhook settings to its administrators (WithAdminUI).</param>
public sealed record WebhookInfoDto(bool Filters, bool Settings);
