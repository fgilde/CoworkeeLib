using Coworkee.Contracts.DataFilters;
using Coworkee.Contracts.Webhooks;

namespace Coworkee.Client.Blazor.Webhooks;

public interface IWebhooksApi
{
    Task<IReadOnlyList<WebhookSubscriptionDto>> GetAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<WebhookEventTypeDto>> GetEventTypesAsync(CancellationToken cancellationToken = default);

    Task<WebhookSecretDto> CreateAsync(WebhookRequest request, CancellationToken cancellationToken = default);

    Task UpdateAsync(Guid id, WebhookRequest request, CancellationToken cancellationToken = default);

    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);

    Task<WebhookSecretDto> GetSecretAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>A new secret, returned once; the old one keeps signing next to it for the grace period (Coworkee:Webhooks:SecretGracePeriod).</summary>
    Task<WebhookSecretDto> RotateSecretAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Queues a test event; the id of its delivery.</summary>
    Task<Guid> SendTestAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<WebhookDeliveryDto>> GetDeliveriesAsync(CancellationToken cancellationToken = default);

    /// <summary>One delivery, e.g. the test delivery the endpoint dialog follows.</summary>
    Task<WebhookDeliveryDto> GetDeliveryAsync(Guid deliveryId, CancellationToken cancellationToken = default);

    /// <summary>The latest deliveries of one endpoint.</summary>
    Task<IReadOnlyList<WebhookDeliveryDto>> GetDeliveriesAsync(Guid subscriptionId, int take, CancellationToken cancellationToken = default);

    /// <summary>Whether filters are allowed and the app offers the webhook settings.</summary>
    Task<WebhookInfoDto> GetInfoAsync(CancellationToken cancellationToken = default);

    /// <summary>The properties a filter on the set may name: those the current user reads.</summary>
    Task<IReadOnlyList<DataFilterFieldDto>> GetFilterFieldsAsync(string entitySet, IReadOnlyCollection<string>? paths = null, CancellationToken cancellationToken = default);

    Task RedeliverAsync(Guid deliveryId, CancellationToken cancellationToken = default);
}
