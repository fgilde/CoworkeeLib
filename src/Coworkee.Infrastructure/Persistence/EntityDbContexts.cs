using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Infrastructure.Persistence;

/// <summary>
/// Which context maps an entity type; the answer per type is kept, models do not change at runtime. Types of models that do change come from an
/// <see cref="IEntityDbContextSource"/>, asked first and never kept.
/// </summary>
public sealed class EntityDbContexts(IEnumerable<ExternalDbContextRegistration> externals, IEnumerable<IEntityDbContextSource> sources)
{
    private readonly ConcurrentDictionary<Type, Type?> _owners = new();
    private readonly IEntityDbContextSource[] _sources = [.. sources];

    /// <summary>The external context of <paramref name="entityType"/>, null when the app's context owns it.</summary>
    public DbContext? For(IServiceProvider services, Type entityType)
    {
        foreach (var source in _sources)
        {
            if (source.For(services, entityType) is { } context)
            {
                // a context opened inside a transaction of the app's context works in it
                if (services.GetService<CoworkeeDbContext>() is { } app)
                {
                    PackageTransactions.Join(context, app);
                }

                return context;
            }
        }

        return _owners.GetOrAdd(entityType, type => externals
                .Select(e => e.ContextType)
                .FirstOrDefault(context => ((DbContext)services.GetRequiredService(context)).Model.FindEntityType(type) is not null))
            is { } owner
            ? (DbContext)services.GetRequiredService(owner)
            : null;
    }

    internal bool HasSources => _sources.Length > 0;

    /// <summary>The contexts the sources opened in this scope so far.</summary>
    internal IEnumerable<DbContext> Opened(IServiceProvider services) => _sources.SelectMany(s => s.Opened(services));

    internal IEnumerable<DbContext> All(IServiceProvider services) =>
        externals.Select(e => (DbContext)services.GetRequiredService(e.ContextType)).Concat(Opened(services));
}
