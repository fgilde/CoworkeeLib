namespace Coworkee.Contracts.Webhooks;

public sealed record WebhookEventTypeDto(string Name, string? Description)
{
    public WebhookEventKind Kind { get; init; } = WebhookEventKind.App;

    /// <summary>The entity set of an entity event ("Products"); its filter is written against this set.</summary>
    public string? EntitySet { get; init; }

    /// <summary>The entity set's title for people ("Document types"), an English text the client translates; null: the client puts the set's name in words.</summary>
    public string? SetTitle { get; init; }

    /// <summary>created, updated or deleted for an entity event; member_added, role_removed and the like for a link of the system sets.</summary>
    public string? Action { get; init; }

    /// <summary>Changed rows come from a watch of rows another system writes (AddRealtimeWatch), not from the app's own saves.</summary>
    public bool Watched { get; init; }

    /// <summary>An event of the library's own sets (users, groups, roles, tenants); <see cref="Description"/> names it ("User created").</summary>
    public bool System { get; init; }
}
