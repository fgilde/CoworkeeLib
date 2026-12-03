using System.Text.Json.Serialization;

namespace Coworkee.Contracts.Webhooks;

/// <summary>When an update passes a webhook's filter. A created row is checked in its new state, a deleted row in its last state.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<WebhookFilterMode>))]
public enum WebhookFilterMode
{
    /// <summary>Every update whose new state matches.</summary>
    NewStateMatches,

    /// <summary>Only the update that makes the row match: it did not match before and matches now.</summary>
    StartsToMatch,
}
