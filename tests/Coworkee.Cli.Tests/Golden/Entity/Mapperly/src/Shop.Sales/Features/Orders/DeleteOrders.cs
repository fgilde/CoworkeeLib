using System.ComponentModel;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Core.Results;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Shop.Sales.Domain;
using Shop.Contracts.Sales;

namespace Shop.Sales.Features.Orders;

[Description("Deletes orders by id.")]
[RequiresPermission(SalesPermissions.Orders.Delete)]
public sealed record DeleteOrdersCommand(IReadOnlyList<Guid> Ids) : ICommand<Result>;

internal sealed class DeleteOrdersHandler(CoworkeeDbContext db) : IHandler<DeleteOrdersCommand, Result>
{
    public async Task<Result> HandleAsync(DeleteOrdersCommand command, CancellationToken cancellationToken)
    {
        var entities = await db.Set<Order>().Where(e => command.Ids.Contains(e.Id)).ToListAsync(cancellationToken);
        if (entities.Count != command.Ids.Distinct().Count())
        {
            return Error.NotFound("sales.order_not_found", "The order does not exist.");
        }

        db.RemoveRange(entities);
        return Result.Success();
    }
}
