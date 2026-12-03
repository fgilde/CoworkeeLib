namespace Coworkee.Contracts.Webhooks;

/// <param name="Secret">Null keeps the stored secret, a new endpoint gets a generated one.</param>
/// <param name="Filters">Per entity set ("Products") the rules of the query builder as JSON a changed row must pass; sets without one send every change. Null keeps the stored filters, an empty map removes them.</param>
/// <param name="FilterMode">When an update passes the filters; null keeps the stored mode (a new endpoint: every change whose new state matches).</param>
public sealed record WebhookRequest(
    string Url, IReadOnlyList<string> Events, string? Description = null, bool IsActive = true, string? Secret = null,
    IReadOnlyDictionary<string, string>? Filters = null, WebhookFilterMode? FilterMode = null);
