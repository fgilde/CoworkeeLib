using Coworkee.Application.Groups;
using Coworkee.Application.Messaging;
using Coworkee.Core.Results;
using Coworkee.Identity.Domain;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.Identity.Groups;

/// <summary>The ids of the current user's memberships in the current tenant and all their ancestors, distinct (what a group-limited entry is matched against).</summary>
public sealed record GetMyGroupLineage : IQuery<Result<IReadOnlyList<Guid>>>;

internal sealed class GetMyGroupLineageHandler(CoworkeeDbContext db, IGroupScope scope) : IHandler<GetMyGroupLineage, Result<IReadOnlyList<Guid>>>
{
    public async Task<Result<IReadOnlyList<Guid>>> HandleAsync(GetMyGroupLineage query, CancellationToken cancellationToken)
    {
        var memberships = await scope.MembershipsAsync(cancellationToken);
        if (memberships.Count == 0)
        {
            return Array.Empty<Guid>();
        }

        var nodes = await scope.NodesAsync(memberships, cancellationToken);
        var codes = nodes.Where(n => n.Code.Length > 0).SelectMany(n => GroupCodes.Prefixes(n.Code)).Distinct().ToList();
        var ancestors = await db.Set<UserGroup>().AsNoTracking().Where(g => EF.Parameter(codes).Contains(g.Code!)).Select(g => g.Id).ToListAsync(cancellationToken);
        return memberships.Concat(ancestors).Distinct().ToList();
    }
}
