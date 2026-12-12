namespace Shop.Contracts.Sales;

public sealed record LineDto(Guid Id, string Product, Guid? OrderId, LineDto.OrderReference? Order)
{
    public sealed record OrderReference(Guid Id, string? Number);
}
