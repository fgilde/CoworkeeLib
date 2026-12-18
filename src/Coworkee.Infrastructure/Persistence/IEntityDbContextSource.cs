using Microsoft.EntityFrameworkCore;

namespace Coworkee.Infrastructure.Persistence;

/// <summary>
/// Contexts whose models change at runtime (entity types emitted while the app runs). <see cref="EntityDbContexts"/> asks the sources before its own
/// answer per type, which it keeps for good.
/// </summary>
public interface IEntityDbContextSource
{
    /// <summary>The context of the scope that maps <paramref name="entityType"/>, null when the source does not know the type.</summary>
    DbContext? For(IServiceProvider services, Type entityType);

    /// <summary>The contexts the scope has opened so far: the unit of work saves those with changes before the app's context.</summary>
    IEnumerable<DbContext> Opened(IServiceProvider services);
}
