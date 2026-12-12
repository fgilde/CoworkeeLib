using Riok.Mapperly.Abstractions;
using Shop.Sales.Domain;
using Shop.Contracts.Sales;

namespace Shop.Sales.Features.Tags;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class TagMapping
{
    public static partial TagDto ToDto(this Tag entity);
}
