using System.ComponentModel;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Core.Results;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Shop.Sales.Domain;
using Shop.Contracts.Sales;

namespace Shop.Sales.Features.Lines;

[Description("Creates a line or changes the one with the id.")]
public sealed record AddEditLineCommand(Guid? Id, AddEditLineRequest Request) : ICommand<Result<LineDto>>;

internal sealed class AddEditLineHandler(CoworkeeDbContext db, IPermissionChecker permissions) : IHandler<AddEditLineCommand, Result<LineDto>>
{
    public async Task<Result<LineDto>> HandleAsync(AddEditLineCommand command, CancellationToken cancellationToken)
    {
        if (!await permissions.IsGrantedAsync(command.Id is null ? SalesPermissions.Lines.Create : SalesPermissions.Lines.Edit, cancellationToken))
        {
            return Error.Forbidden("sales.line_forbidden", "You may not do this.");
        }

        var referencedOrder = command.Request.OrderId is { } orderId ? await db.Set<Order>().SingleOrDefaultAsync(r => r.Id == orderId, cancellationToken) : null;
        if (command.Request.OrderId is not null && referencedOrder is null)
        {
            return Error.Validation("OrderId", "The order does not exist.");
        }

        var entity = command.Id is { } id ? await db.Set<Line>().SingleOrDefaultAsync(e => e.Id == id, cancellationToken) : Add();
        if (entity is null)
        {
            return Error.NotFound("sales.line_not_found", "The line does not exist.");
        }

        entity.Product = command.Request.Product.Trim();
        entity.OrderId = command.Request.OrderId;
        entity.Order = referencedOrder;
        return entity.ToDto();
    }

    private Line Add()
    {
        var entity = new Line();
        db.Add(entity);
        return entity;
    }
}
