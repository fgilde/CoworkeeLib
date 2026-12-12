using Riok.Mapperly.Abstractions;
using Shop.Sales.Domain;
using Shop.Contracts.Sales;

namespace Shop.Sales.Features.Lines;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class LineMapping
{
    public static partial LineDto ToDto(this Line entity);
}
