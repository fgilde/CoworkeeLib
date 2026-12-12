using Shop.Sales.Domain;
using Shop.Contracts.Sales;

namespace Shop.Sales.Features.Lines;

internal static class LineMapping
{
    public static LineDto ToDto(this Line entity) => new(entity.Id, entity.Product, entity.OrderId, entity.Order is null ? null : new LineDto.OrderReference(entity.Order.Id, entity.Order.Number));
}
