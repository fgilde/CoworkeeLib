using Shop.Contracts.Sales;

namespace Shop.Web.Client.Api;

public interface ILinesApi
{
    Task SaveAsync(Guid? id, AddEditLineRequest request, CancellationToken cancellationToken = default);

    Task DeleteAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken = default);
}
