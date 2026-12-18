using Coworkee.Core.Security;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.DynamicEntities.Persistence;

/// <summary>
/// The contexts of the records. A scope has one, for the snapshot of the first record type it asks for; a type of another snapshot in the same
/// scope is refused with <see cref="DynamicSchemaChangedException"/>: one piece of work never mixes two shapes of the schemas.
/// </summary>
public sealed class DynamicContexts : IEntityDbContextSource, IDisposable
{
    // EF's cache of the dynamic context (models, compiled queries): the package's own, so a new snapshot can empty it. EF would keep every model
    // until its size limit is reached, and a model of a hundred columns is about a megabyte.
    private readonly MemoryCache _cache = new(new MemoryCacheOptions { SizeLimit = 10240 });
    private readonly Lock _gate = new();

    // work that began on an earlier snapshot keeps it alive (its context); nothing else does
    private readonly List<WeakReference<DynamicModelSnapshot>> _earlier = [];
    private volatile DynamicModelSnapshot _current = DynamicModelSnapshot.Empty;

    /// <summary>The snapshot new work begins with.</summary>
    public DynamicModelSnapshot Current => _current;

    /// <summary>Makes <paramref name="snapshot"/> the current one. Contexts in use keep their snapshot and their model.</summary>
    public void Use(DynamicModelSnapshot snapshot)
    {
        lock (_gate)
        {
            _earlier.RemoveAll(e => !e.TryGetTarget(out var alive) || ReferenceEquals(alive, snapshot));
            if (!ReferenceEquals(_current, snapshot))
            {
                _earlier.Add(new(_current));
            }

            _current = snapshot;
        }

        // every entry belongs to a snapshot before; the model of the current one is built again when it is asked for
        _cache.Clear();
    }

    /// <summary>
    /// A context for <paramref name="snapshot"/> on the connection of the scope's app context, with the scope's interceptors. The caller disposes it,
    /// and puts it into a transaction of the app's context that is already open (<see cref="CoworkeeInterceptors.UseConnectionOf"/>).
    /// </summary>
    public DynamicEntitiesDbContext Create(IServiceProvider services, DynamicModelSnapshot snapshot)
    {
        var options = new DbContextOptionsBuilder<DynamicEntitiesDbContext>();
        options.UseConnectionOf(services.GetRequiredService<CoworkeeDbContext>())
            .UseApplicationServiceProvider(services)
            .UseMemoryCache(_cache)
            .ReplaceService<IModelCacheKeyFactory, DynamicModelCacheKeyFactory>()
            // a host has one cache, so one internal provider; several hosts in one process (tests) have several
            .ConfigureWarnings(w => w.Ignore(CoreEventId.ManyServiceProvidersCreatedWarning, SqliteEventId.SchemaConfiguredWarning))
            .AddCoworkeeInterceptors(services);
        return new DynamicEntitiesDbContext(options.Options, services.GetRequiredService<ICurrentUser>(), snapshot);
    }

    public DbContext? For(IServiceProvider services, Type entityType)
    {
        if (entityType.IsAbstract || !typeof(DynamicRecord).IsAssignableFrom(entityType))
        {
            return null;
        }

        var scope = services.GetRequiredService<DynamicScope>();
        if (scope.Context is { } opened)
        {
            return opened.Snapshot.Find(entityType) is not null ? opened : throw new DynamicSchemaChangedException();
        }

        return scope.Context = Create(services, Owner(entityType) ?? throw new DynamicSchemaChangedException());
    }

    public IEnumerable<DbContext> Opened(IServiceProvider services) => services.GetRequiredService<DynamicScope>().Context is { } context ? [context] : [];

    public void Dispose() => _cache.Dispose();

    // by the type itself, never by name: EF finds an entity type of another generation under the same name
    private DynamicModelSnapshot? Owner(Type type)
    {
        if (_current.Find(type) is not null)
        {
            return _current;
        }

        lock (_gate)
        {
            foreach (var earlier in _earlier)
            {
                if (earlier.TryGetTarget(out var snapshot) && snapshot.Find(type) is not null)
                {
                    return snapshot;
                }
            }
        }

        return null;
    }
}

/// <summary>The dynamic context of one scope.</summary>
internal sealed class DynamicScope : IDisposable
{
    public DynamicEntitiesDbContext? Context { get; set; }

    public void Dispose() => Context?.Dispose();
}
