namespace Coworkee.Contracts.Webhooks;

/// <param name="Filters">Webhooks may have filters (WebhookOptions.Filters or its setting).</param>
/// <param name="Settings">The app offers the webhook settings to its administrators (WithAdminUI).</param>
/// <param name="MidwayCaptureUrl">An address of the capture listener of the app host's Midway, a test target the endpoint dialog offers; null without Midway.</param>
/// <param name="AllEndpoints">The reader sees every endpoint of the organisation (Webhooks.ManageAll), not only his own.</param>
public sealed record WebhookInfoDto(bool Filters, bool Settings, string? MidwayCaptureUrl = null, bool AllEndpoints = false);
