using Coworkee.Contracts.Webhooks;
using Coworkee.Domain;

namespace Coworkee.Webhooks;

/// <summary>An endpoint of a tenant; a change reloads the open webhook pages of the tenant (the event names the endpoint, never its secret).</summary>
[Realtime(WebhookPermissions.Manage)]
public sealed class WebhookSubscription : AuditedEntity, IMultiTenant
{
    public Guid TenantId { get; set; }

    public required string Url { get; set; }

    public string? Description { get; set; }

    public List<string> Events { get; set; } = [];

    /// <summary>Per entity set ("Products") the rules of the query builder as JSON a changed row must pass to be sent; read as the owner.</summary>
    public Dictionary<string, string> Filters { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public WebhookFilterMode FilterMode { get; set; }

    /// <summary>The signing secret, protected with Data Protection.</summary>
    public required string ProtectedSecret { get; set; }

    /// <summary>The secret before the last rotation, protected; deliveries are signed with it too until <see cref="PreviousSecretUntil"/>.</summary>
    public string? PreviousProtectedSecret { get; set; }

    public DateTimeOffset? PreviousSecretUntil { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>Who created the endpoint: event data is shaped by what this user may read. Someone else who changes it (Webhooks.ManageAll) does not take it over.</summary>
    public Guid OwnerId { get; set; }

    public int ConsecutiveFailures { get; set; }

    public DateTimeOffset? DisabledAt { get; set; }

    public bool Wants(string eventType) => eventType == WebhookEventTypes.Test || Wants(Events, eventType);

    /// <summary>Whether the patterns take the event: exact names, "products.*" or "*".</summary>
    public static bool Wants(IEnumerable<string> patterns, string eventType) => patterns.Any(e => Matches(e, eventType));

    /// <summary>The filter of the set, null when the endpoint takes every change of it.</summary>
    public string? FilterOf(string entitySet) => Filters.GetValueOrDefault(entitySet);

    // "*" takes everything, "products.*" every event of the products
    private static bool Matches(string pattern, string eventType) =>
        pattern == WebhookEventTypes.All || pattern == eventType || (pattern.EndsWith(".*", StringComparison.Ordinal) && eventType.StartsWith(pattern[..^1], StringComparison.Ordinal));
}
