using Coworkee.Application.Messaging;
using Coworkee.Core.Results;
using Coworkee.Infrastructure.Persistence;

namespace Coworkee.Auditing.History;

/// <summary>An entity set whose records show their history and can go back to an earlier state through the app's own update command.</summary>
public abstract class EntityHistoryRegistration(Type entityType, string entitySet, string restorePermission)
{
    public Type EntityType { get; } = entityType;

    public string EntitySet { get; } = entitySet;

    public string RestorePermission { get; } = restorePermission;

    /// <summary>
    /// The registration AddEntityHistory makes for a set of the app's code, for a type only known while the app runs; hand it out through an
    /// <see cref="IEntityHistorySource"/>. <paramref name="toCommand"/> turns a record (an instance of <paramref name="entityType"/>, filled with
    /// the earlier values) into the update command a restore sends, so its permissions, validation and audit apply.
    /// </summary>
    /// <exception cref="InvalidOperationException">The type has no Guid Id.</exception>
    public static EntityHistoryRegistration Create(Type entityType, string entitySet, string restorePermission, Func<object, IRequest<Result>> toCommand)
    {
        ArgumentNullException.ThrowIfNull(entityType);
        ArgumentException.ThrowIfNullOrWhiteSpace(entitySet);
        ArgumentException.ThrowIfNullOrWhiteSpace(restorePermission);
        ArgumentNullException.ThrowIfNull(toCommand);
        if (entityType.IsValueType || entityType.GetProperty("Id")?.PropertyType != typeof(Guid))
        {
            throw new InvalidOperationException($"Entity history needs a Guid Id property on {entityType.Name}; entities keyed otherwise cannot use it.");
        }

        // Func<object, ...> is a Func<TEntity, ...> for every class TEntity (the parameter is contravariant)
        return (EntityHistoryRegistration)Activator.CreateInstance(
            typeof(EntityHistoryRegistration<,>).MakeGenericType(entityType, typeof(Result)), entitySet, restorePermission, toCommand)!;
    }

    /// <summary>The record as the current user may read it, soft deleted ones included, not tracked.</summary>
    internal abstract Task<object?> FindAsync(IServiceProvider services, Guid id, CancellationToken cancellationToken);

    internal abstract Task<IReadOnlyList<object>> DeletedAsync(IServiceProvider services, int take, CancellationToken cancellationToken);

    /// <summary>Clears the soft delete flag on the tracked record in <paramref name="db"/>, the context that maps the type, so the update command finds it again.</summary>
    internal abstract Task<bool> UndeleteAsync(CoworkeeDbContext db, Guid id, CancellationToken cancellationToken);

    internal abstract Task<Result> SendAsync(IDispatcher dispatcher, object entity, CancellationToken cancellationToken);
}
