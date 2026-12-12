using Shop.Contracts.Sales;

namespace Shop.Web.Client.Api;

public interface IOrdersApi
{
    Task SaveAsync(Guid? id, AddEditOrderRequest request, CancellationToken cancellationToken = default);

    Task DeleteAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken = default);
}
