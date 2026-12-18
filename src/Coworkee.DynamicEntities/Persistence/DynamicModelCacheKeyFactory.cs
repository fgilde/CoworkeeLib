using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Coworkee.DynamicEntities.Persistence;

/// <summary>
/// One model per snapshot, that is per generation. The key is the snapshot itself and not its number: indexes follow the current version without
/// changing a type, and two snapshots may carry one number (a host builds the next one before it is stored).
/// </summary>
internal sealed class DynamicModelCacheKeyFactory : IModelCacheKeyFactory
{
    public object Create(DbContext context, bool designTime) => (context.GetType(), (context as DynamicEntitiesDbContext)?.Snapshot, designTime);
}
