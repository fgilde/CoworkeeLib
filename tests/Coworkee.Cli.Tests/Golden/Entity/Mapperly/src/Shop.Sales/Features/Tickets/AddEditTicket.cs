using System.ComponentModel;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Core.Results;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Shop.Sales.Domain;
using Shop.Contracts.Sales;

namespace Shop.Sales.Features.Tickets;

[Description("Creates a ticket or changes the one with the id.")]
public sealed record AddEditTicketCommand(Guid? Id, AddEditTicketRequest Request) : ICommand<Result<TicketDto>>;

internal sealed class AddEditTicketHandler(CoworkeeDbContext db, IPermissionChecker permissions) : IHandler<AddEditTicketCommand, Result<TicketDto>>
{
    public async Task<Result<TicketDto>> HandleAsync(AddEditTicketCommand command, CancellationToken cancellationToken)
    {
        if (!await permissions.IsGrantedAsync(command.Id is null ? SalesPermissions.Tickets.Create : SalesPermissions.Tickets.Edit, cancellationToken))
        {
            return Error.Forbidden("sales.ticket_forbidden", "You may not do this.");
        }

        var entity = command.Id is { } id ? await db.Set<Ticket>().SingleOrDefaultAsync(e => e.Id == id, cancellationToken) : Add();
        if (entity is null)
        {
            return Error.NotFound("sales.ticket_not_found", "The ticket does not exist.");
        }

        entity.Title = command.Request.Title.Trim();
        return entity.ToDto();
    }

    private Ticket Add()
    {
        var entity = new Ticket();
        db.Add(entity);
        return entity;
    }
}
