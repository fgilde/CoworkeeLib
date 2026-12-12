using Shop.Sales.Domain;
using Shop.Contracts.Sales;

namespace Shop.Sales.Features.Tags;

internal static class TagMapping
{
    public static TagDto ToDto(this Tag entity) => new(entity.Id, entity.Weight);
}
