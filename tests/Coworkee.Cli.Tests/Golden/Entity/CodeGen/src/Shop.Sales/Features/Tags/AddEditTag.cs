using System.ComponentModel;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Core.Results;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Shop.Sales.Domain;
using Shop.Contracts.Sales;

namespace Shop.Sales.Features.Tags;

[Description("Creates a tag or changes the one with the id.")]
public sealed record AddEditTagCommand(Guid? Id, AddEditTagRequest Request) : ICommand<Result<TagDto>>;

internal sealed class AddEditTagHandler(CoworkeeDbContext db, IPermissionChecker permissions) : IHandler<AddEditTagCommand, Result<TagDto>>
{
    public async Task<Result<TagDto>> HandleAsync(AddEditTagCommand command, CancellationToken cancellationToken)
    {
        if (!await permissions.IsGrantedAsync(command.Id is null ? SalesPermissions.Tags.Create : SalesPermissions.Tags.Edit, cancellationToken))
        {
            return Error.Forbidden("sales.tag_forbidden", "You may not do this.");
        }

        var entity = command.Id is { } id ? await db.Set<Tag>().SingleOrDefaultAsync(e => e.Id == id, cancellationToken) : Add();
        if (entity is null)
        {
            return Error.NotFound("sales.tag_not_found", "The tag does not exist.");
        }

        entity.Weight = command.Request.Weight;
        return entity.ToDto();
    }

    private Tag Add()
    {
        var entity = new Tag();
        db.Add(entity);
        return entity;
    }
}
