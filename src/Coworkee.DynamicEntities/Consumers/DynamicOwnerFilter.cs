using System.Linq.Expressions;
using Coworkee.DynamicEntities.Domain;
using Coworkee.Infrastructure.Persistence;
using Coworkee.OData;

namespace Coworkee.DynamicEntities.Consumers;

/// <summary>
/// A record that belongs to another one is seen only by who sees its owner: the owner's tenant limits, data filters and its own owner apply
/// (<see cref="ODataChildFilters"/>), at every level. Registered for every entity type; only record types with an owner are looked at.
/// </summary>
internal sealed class DynamicOwnerFilter<TEntity>(IServiceProvider services) : IODataEntityFilter<TEntity>
    where TEntity : class
{
    public Task<IQueryable<TEntity>> ApplyAsync(IQueryable<TEntity> query, CancellationToken cancellationToken)
    {
        // by the model that maps the type, not by the snapshot: a request that began on the type of an earlier shape keeps the owner it had
        if (!typeof(DynamicRecord).IsAssignableFrom(typeof(TEntity))
            || services.DbContextFor(typeof(TEntity)).Model.FindEntityType(typeof(TEntity))?.GetForeignKeys()
                .FirstOrDefault(k => k.Properties is [{ Name: nameof(DynamicRecord.OwnerId) }])?.DependentToPrincipal?.PropertyInfo is not { } owner)
        {
            return Task.FromResult(query);
        }

        var child = Expression.Parameter(typeof(TEntity), "c");
        return (Task<IQueryable<TEntity>>)typeof(ODataChildFilters).GetMethod(nameof(ODataChildFilters.ApplyAsync))!.MakeGenericMethod(typeof(TEntity), owner.PropertyType)
            .Invoke(null, [services, query, Expression.Lambda(Expression.Property(child, owner), child), cancellationToken])!;
    }
}
