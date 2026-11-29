using Coworkee.Application.Authorization;
using Coworkee.Application.Groups;
using Coworkee.Application.Messaging;
using Coworkee.Core.Results;
using Coworkee.Identity.Domain;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.Identity.Groups;

internal sealed class GetGroupSubtreeIdsHandler(CoworkeeDbContext db, IPermissionChecker permissions, IGroupScope scope) : IHandler<GetGroupSubtreeIds, Result<IReadOnlyList<Guid>>>
{
    public async Task<Result<IReadOnlyList<Guid>>> HandleAsync(GetGroupSubtreeIds query, CancellationToken cancellationToken)
    {
        if (!await GroupNodes.CanBrowseAsync(permissions, cancellationToken))
        {
            return GroupNodes.NoBrowse;
        }

        var code = await db.Set<UserGroup>().Where(g => g.Id == query.Id).Select(g => g.Code).SingleOrDefaultAsync(cancellationToken);
        if (code is null)
        {
            return GroupErrors.NotFound;
        }

        var below = await db.Set<UserGroup>().AsNoTracking().Where(g => g.Code!.StartsWith(code + ".")).Select(g => g.Id).ToListAsync(cancellationToken);
        return below.Intersect(await scope.AccessibleAsync(cancellationToken)).ToList();
    }
}
