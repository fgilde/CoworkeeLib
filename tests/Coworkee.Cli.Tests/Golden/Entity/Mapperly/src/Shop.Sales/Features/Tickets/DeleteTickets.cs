using System.ComponentModel;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Core.Results;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Shop.Sales.Domain;
using Shop.Contracts.Sales;

namespace Shop.Sales.Features.Tickets;

[Description("Deletes tickets by id.")]
[RequiresPermission(SalesPermissions.Tickets.Delete)]
public sealed record DeleteTicketsCommand(IReadOnlyList<Guid> Ids) : ICommand<Result>;

internal sealed class DeleteTicketsHandler(CoworkeeDbContext db) : IHandler<DeleteTicketsCommand, Result>
{
    public async Task<Result> HandleAsync(DeleteTicketsCommand command, CancellationToken cancellationToken)
    {
        var entities = await db.Set<Ticket>().Where(e => command.Ids.Contains(e.Id)).ToListAsync(cancellationToken);
        if (entities.Count != command.Ids.Distinct().Count())
        {
            return Error.NotFound("sales.ticket_not_found", "The ticket does not exist.");
        }

        db.RemoveRange(entities);
        return Result.Success();
    }
}
