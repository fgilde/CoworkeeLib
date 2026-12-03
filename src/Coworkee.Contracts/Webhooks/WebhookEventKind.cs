using System.Text.Json.Serialization;

namespace Coworkee.Contracts.Webhooks;

[JsonConverter(typeof(JsonStringEnumConverter<WebhookEventKind>))]
public enum WebhookEventKind
{
    /// <summary>A change of an entity set: created, updated or deleted.</summary>
    Entity,

    /// <summary>An event the app publishes itself.</summary>
    App,

    /// <summary>A domain event of another module, e.g. workflow.transitioned.</summary>
    Domain,
}
