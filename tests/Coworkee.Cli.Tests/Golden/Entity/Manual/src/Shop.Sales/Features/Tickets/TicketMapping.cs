using Shop.Sales.Domain;
using Shop.Contracts.Sales;

namespace Shop.Sales.Features.Tickets;

internal static class TicketMapping
{
    public static TicketDto ToDto(this Ticket entity) => new(entity.Id, entity.Title, entity.Status);
}
