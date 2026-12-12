using Shop.Sales.Domain;
using Shop.Contracts.Sales;

namespace Shop.Sales.Features.Orders;

internal static class OrderMapping
{
    public static OrderDto ToDto(this Order entity) => new(entity.Id, entity.Number, entity.CustomerId, entity.Customer is null ? null : new OrderDto.CustomerReference(entity.Customer.Id, entity.Customer.Name), entity.Status, entity.Total, entity.Weight, entity.Count, entity.Due, entity.Pickup, entity.ShippedAt, entity.Contact, entity.Mail, entity.Site, entity.Note, entity.Gift, entity.Express, entity.Code, entity.Tag);
}
