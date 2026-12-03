using Coworkee.Client.Blazor.Api;
using Coworkee.Contracts.DataFilters;
using Coworkee.Contracts.Webhooks;

namespace Coworkee.Client.Blazor.Webhooks;

internal sealed class WebhooksApi(HttpClient http) : ApiClientBase(http), IWebhooksApi
{
    private const string Root = "api/v1/webhooks";

    public async Task<IReadOnlyList<WebhookSubscriptionDto>> GetAsync(CancellationToken cancellationToken = default) =>
        await GetAsync<WebhookSubscriptionDto[]>(Root, cancellationToken);

    public async Task<IReadOnlyList<WebhookEventTypeDto>> GetEventTypesAsync(CancellationToken cancellationToken = default) =>
        await GetAsync<WebhookEventTypeDto[]>($"{Root}/event-types", cancellationToken);

    public Task<WebhookSecretDto> CreateAsync(WebhookRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<WebhookSecretDto>(HttpMethod.Post, Root, request, cancellationToken);

    public Task UpdateAsync(Guid id, WebhookRequest request, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Put, $"{Root}/{id}", request, cancellationToken);

    public Task DeleteAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Delete, $"{Root}/{id}", null, cancellationToken);

    public Task<WebhookSecretDto> RotateSecretAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendAsync<WebhookSecretDto>(HttpMethod.Post, $"{Root}/{id}/rotate-secret", null, cancellationToken);

    public Task<WebhookSecretDto> GetSecretAsync(Guid id, CancellationToken cancellationToken = default) =>
        GetAsync<WebhookSecretDto>($"{Root}/{id}/secret", cancellationToken);

    public Task<Guid> SendTestAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendAsync<Guid>(HttpMethod.Post, $"{Root}/{id}/test", null, cancellationToken);

    public async Task<IReadOnlyList<WebhookDeliveryDto>> GetDeliveriesAsync(Guid subscriptionId, int take, CancellationToken cancellationToken = default) =>
        await GetAsync<WebhookDeliveryDto[]>($"{Root}/deliveries?subscriptionId={subscriptionId}&take={take}", cancellationToken);

    public Task<WebhookDeliveryDto> GetDeliveryAsync(Guid deliveryId, CancellationToken cancellationToken = default) =>
        GetAsync<WebhookDeliveryDto>($"{Root}/deliveries/{deliveryId}", cancellationToken);

    public Task<WebhookInfoDto> GetInfoAsync(CancellationToken cancellationToken = default) => GetAsync<WebhookInfoDto>($"{Root}/info", cancellationToken);

    public async Task<IReadOnlyList<DataFilterFieldDto>> GetFilterFieldsAsync(string entitySet, IReadOnlyCollection<string>? paths = null, CancellationToken cancellationToken = default) =>
        await GetAsync<DataFilterFieldDto[]>(
            $"{Root}/fields/{Uri.EscapeDataString(entitySet)}" + (paths is { Count: > 0 } ? "?" + string.Join('&', paths.Select(p => "path=" + Uri.EscapeDataString(p))) : string.Empty),
            cancellationToken);

    public async Task<IReadOnlyList<WebhookDeliveryDto>> GetDeliveriesAsync(CancellationToken cancellationToken = default) =>
        await GetAsync<WebhookDeliveryDto[]>($"{Root}/deliveries", cancellationToken);

    public Task RedeliverAsync(Guid deliveryId, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Post, $"{Root}/deliveries/{deliveryId}/redeliver", null, cancellationToken);
}
