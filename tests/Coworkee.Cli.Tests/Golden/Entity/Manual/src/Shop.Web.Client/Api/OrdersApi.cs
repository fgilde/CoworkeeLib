using Coworkee.Client.Blazor.Api;
using Shop.Contracts;
using Shop.Contracts.Sales;

namespace Shop.Web.Client.Api;

internal sealed class OrdersApi(HttpClient http) : ApiClientBase(http), IOrdersApi
{
    private const string Resource = "api/v1/orders";

    public Task SaveAsync(Guid? id, AddEditOrderRequest request, CancellationToken cancellationToken = default) =>
        id is { } existing ? SendAsync(HttpMethod.Put, $"{Resource}/{existing}", request, cancellationToken) : SendAsync(HttpMethod.Post, Resource, request, cancellationToken);

    public Task DeleteAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Post, $"{Resource}/delete", new IdsRequest(ids), cancellationToken);
}
