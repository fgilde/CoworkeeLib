namespace Coworkee.Contracts.Webhooks;

public sealed record WebhookSubscriptionDto(
    Guid Id, string Url, string? Description, IReadOnlyList<string> Events, bool IsActive, int ConsecutiveFailures, DateTimeOffset? DisabledAt, DateTimeOffset CreatedAt)
{
    /// <summary>After a rotation, deliveries carry the old secret's signature too until then.</summary>
    public DateTimeOffset? PreviousSecretUntil { get; init; }

    /// <summary>Per entity set the rules (query builder JSON) a changed row must pass.</summary>
    public IReadOnlyDictionary<string, string> Filters { get; init; } = new Dictionary<string, string>();

    public WebhookFilterMode FilterMode { get; init; }

    /// <summary>Who created the endpoint: it receives what this user may read.</summary>
    public Guid OwnerId { get; init; }

    /// <summary>The owner's display name.</summary>
    public string? Owner { get; init; }
}
