using Riok.Mapperly.Abstractions;
using Shop.Sales.Domain;
using Shop.Contracts.Sales;

namespace Shop.Sales.Features.Tickets;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class TicketMapping
{
    public static partial TicketDto ToDto(this Ticket entity);
}
