using System.ComponentModel;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Core.Results;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Shop.Sales.Domain;
using Shop.Contracts.Sales;

namespace Shop.Sales.Features.Lines;

[Description("Deletes lines by id.")]
[RequiresPermission(SalesPermissions.Lines.Delete)]
public sealed record DeleteLinesCommand(IReadOnlyList<Guid> Ids) : ICommand<Result>;

internal sealed class DeleteLinesHandler(CoworkeeDbContext db) : IHandler<DeleteLinesCommand, Result>
{
    public async Task<Result> HandleAsync(DeleteLinesCommand command, CancellationToken cancellationToken)
    {
        var entities = await db.Set<Line>().Where(e => command.Ids.Contains(e.Id)).ToListAsync(cancellationToken);
        if (entities.Count != command.Ids.Distinct().Count())
        {
            return Error.NotFound("sales.line_not_found", "The line does not exist.");
        }

        db.RemoveRange(entities);
        return Result.Success();
    }
}
