using System.ComponentModel;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Core.Results;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Shop.Sales.Domain;
using Shop.Contracts.Sales;

namespace Shop.Sales.Features.Tags;

[Description("Deletes tags by id.")]
[RequiresPermission(SalesPermissions.Tags.Delete)]
public sealed record DeleteTagsCommand(IReadOnlyList<Guid> Ids) : ICommand<Result>;

internal sealed class DeleteTagsHandler(CoworkeeDbContext db) : IHandler<DeleteTagsCommand, Result>
{
    public async Task<Result> HandleAsync(DeleteTagsCommand command, CancellationToken cancellationToken)
    {
        var entities = await db.Set<Tag>().Where(e => command.Ids.Contains(e.Id)).ToListAsync(cancellationToken);
        if (entities.Count != command.Ids.Distinct().Count())
        {
            return Error.NotFound("sales.tag_not_found", "The tag does not exist.");
        }

        db.RemoveRange(entities);
        return Result.Success();
    }
}
