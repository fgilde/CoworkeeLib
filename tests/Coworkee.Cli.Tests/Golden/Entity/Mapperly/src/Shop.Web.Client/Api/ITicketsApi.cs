using Shop.Contracts.Sales;

namespace Shop.Web.Client.Api;

public interface ITicketsApi
{
    Task SaveAsync(Guid? id, AddEditTicketRequest request, CancellationToken cancellationToken = default);

    Task DeleteAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken = default);
}
