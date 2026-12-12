using Riok.Mapperly.Abstractions;
using Shop.Sales.Domain;
using Shop.Contracts.Sales;

namespace Shop.Sales.Features.Orders;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class OrderMapping
{
    public static partial OrderDto ToDto(this Order entity);
}
