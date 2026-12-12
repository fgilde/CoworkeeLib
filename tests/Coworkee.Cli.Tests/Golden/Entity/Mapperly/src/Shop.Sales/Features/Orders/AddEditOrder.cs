using System.ComponentModel;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Core.Results;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Shop.Sales.Domain;
using Shop.Contracts.Sales;
using Shop.Crm.Domain;

namespace Shop.Sales.Features.Orders;

[Description("Creates a order or changes the one with the id.")]
public sealed record AddEditOrderCommand(Guid? Id, AddEditOrderRequest Request) : ICommand<Result<OrderDto>>;

internal sealed class AddEditOrderHandler(CoworkeeDbContext db, IPermissionChecker permissions) : IHandler<AddEditOrderCommand, Result<OrderDto>>
{
    public async Task<Result<OrderDto>> HandleAsync(AddEditOrderCommand command, CancellationToken cancellationToken)
    {
        if (!await permissions.IsGrantedAsync(command.Id is null ? SalesPermissions.Orders.Create : SalesPermissions.Orders.Edit, cancellationToken))
        {
            return Error.Forbidden("sales.order_forbidden", "You may not do this.");
        }

        var referencedCustomer = await db.Set<Customer>().SingleOrDefaultAsync(r => r.Id == command.Request.CustomerId, cancellationToken);
        if (referencedCustomer is null)
        {
            return Error.Validation("CustomerId", "The customer does not exist.");
        }

        var entity = command.Id is { } id ? await db.Set<Order>().SingleOrDefaultAsync(e => e.Id == id, cancellationToken) : Add();
        if (entity is null)
        {
            return Error.NotFound("sales.order_not_found", "The order does not exist.");
        }

        entity.Number = command.Request.Number.Trim();
        entity.CustomerId = command.Request.CustomerId;
        entity.Customer = referencedCustomer;
        entity.Status = command.Request.Status;
        entity.Total = command.Request.Total;
        entity.Weight = command.Request.Weight;
        entity.Count = command.Request.Count;
        entity.Due = command.Request.Due;
        entity.Pickup = command.Request.Pickup;
        entity.ShippedAt = command.Request.ShippedAt;
        entity.Contact = command.Request.Contact.Trim();
        entity.Mail = command.Request.Mail?.Trim();
        entity.Site = command.Request.Site?.Trim();
        entity.Note = command.Request.Note?.Trim();
        entity.Gift = command.Request.Gift;
        entity.Express = command.Request.Express;
        entity.Code = command.Request.Code?.Trim();
        entity.Tag = command.Request.Tag?.Trim();
        if (await db.Set<Order>().AnyAsync(e => e.Id != entity.Id && e.Number == entity.Number, cancellationToken))
        {
            return Error.Conflict("sales.order_number_taken", "Another order has this number.");
        }

        if (entity.Code is not null && await db.Set<Order>().AnyAsync(e => e.Id != entity.Id && e.Code == entity.Code, cancellationToken))
        {
            return Error.Conflict("sales.order_code_taken", "Another order has this code.");
        }

        return entity.ToDto();
    }

    private Order Add()
    {
        var entity = new Order();
        db.Add(entity);
        return entity;
    }
}
