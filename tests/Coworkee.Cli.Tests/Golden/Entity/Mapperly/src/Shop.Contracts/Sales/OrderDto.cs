namespace Shop.Contracts.Sales;

public sealed record OrderDto(Guid Id, string Number, Guid CustomerId, OrderDto.CustomerReference? Customer, OrderStatus Status, decimal Total, decimal? Weight, int? Count, DateOnly? Due, TimeOnly? Pickup, DateTimeOffset? ShippedAt, string Contact, string? Mail, string? Site, string? Note, bool Gift, bool? Express, string? Code, string? Tag)
{
    public sealed record CustomerReference(Guid Id, string? Name);
}
