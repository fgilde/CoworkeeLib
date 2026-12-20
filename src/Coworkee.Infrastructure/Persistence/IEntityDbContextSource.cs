using Microsoft.EntityFrameworkCore;

namespace Coworkee.Infrastructure.Persistence;

/// <summary>
/// Contexts of a package, also ones whose models change at runtime (entity types emitted while the app runs). <see cref="EntityDbContexts"/> asks the
/// sources before its own answer per type, which it keeps for good; an answer of a source is never kept. A context on the connection of the app's context
/// (<see cref="CoworkeeInterceptors.UseConnectionOf"/>) works in its transaction and is saved by the unit of work in one transaction with it.
/// </summary>
/// <remarks>
/// Register a source as a singleton (<see cref="EntityDbContexts"/> is one and is resolved while the options of the app's context are built; a scoped
/// source fails under scope validation); the contexts come from the scope handed in. Transactions begin on the app's context only: a context of a source
/// follows it and never begins one the app's context should join.
/// </remarks>
public interface IEntityDbContextSource
{
    /// <summary>The context of the scope that maps <paramref name="entityType"/>, null when the source does not know the type.</summary>
    DbContext? For(IServiceProvider services, Type entityType);

    /// <summary>The contexts the scope has opened so far, without opening one: the unit of work saves those with changes before the app's context.</summary>
    IEnumerable<DbContext> Opened(IServiceProvider services);
}
