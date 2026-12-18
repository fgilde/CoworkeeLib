using System.Linq.Expressions;
using Coworkee.Infrastructure.Persistence;

namespace Coworkee.OData;

/// <summary>Shows a child row only when its parent is visible through the parent's row filters; see <see cref="ODataServiceCollectionExtensions.AddODataChildFilter{TChild, TParent}"/>.</summary>
internal sealed class ODataChildFilter<TChild, TParent>(IServiceProvider services, Expression<Func<TChild, TParent?>> parent) : IODataEntityFilter<TChild>
    where TChild : class
    where TParent : class
{
    public Task<IQueryable<TChild>> ApplyAsync(IQueryable<TChild> query, CancellationToken cancellationToken) =>
        ODataChildFilters.ApplyAsync(services, query, parent, cancellationToken);
}

/// <summary>The child filter as a call, for row filters of types that are not known at startup (sets added at runtime).</summary>
public static class ODataChildFilters
{
    /// <summary>
    /// <paramref name="query"/> narrowed to the rows whose <paramref name="parent"/> is visible through the parent's row filters
    /// (<see cref="ODataEntityAccess.VisibleAsync{TEntity}"/>); rows without a parent are hidden. Both types live in the same database context.
    /// </summary>
    public static async Task<IQueryable<TChild>> ApplyAsync<TChild, TParent>(
        IServiceProvider services, IQueryable<TChild> query, Expression<Func<TChild, TParent?>> parent, CancellationToken cancellationToken)
        where TChild : class
        where TParent : class
    {
        var parentContext = services.DbContextFor(typeof(TParent));
        if (parentContext != services.DbContextFor(typeof(TChild)))
        {
            throw new InvalidOperationException($"The child filter of {typeof(TChild).Name} needs {typeof(TParent).Name} in the same database.");
        }

        var parents = await ODataEntityAccess.VisibleAsync<TParent>(services, cancellationToken);
        var key = parentContext.Model.FindEntityType(typeof(TParent))!.FindPrimaryKey()!.Properties.Single().Name;

        // child => parents.Any(p => p.Id == child.Parent.Id); EF reads child.Parent.Id from the foreign key, no join
        var p = Expression.Parameter(typeof(TParent), "p");
        var sameKey = Expression.Lambda<Func<TParent, bool>>(Expression.Equal(Expression.Property(p, key), Expression.Property(parent.Body, key)), p);
        var any = Expression.Call(typeof(Queryable), nameof(Queryable.Any), [typeof(TParent)], parents.Expression, Expression.Quote(sameKey));
        return query.Where(Expression.Lambda<Func<TChild, bool>>(any, parent.Parameters));
    }
}
