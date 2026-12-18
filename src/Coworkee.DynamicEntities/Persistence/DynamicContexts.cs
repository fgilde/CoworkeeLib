using Coworkee.Core.Security;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.DynamicEntities.Persistence;

/// <summary>
/// The contexts of the records. A scope has one per snapshot it works with: work that began on a record type of an earlier snapshot keeps the model
/// that has that type, and gets the current one for the types of now. All of them are on the connection and in the transaction of the scope's app
/// context, and the unit of work saves them all.
/// </summary>
public sealed class DynamicContexts : IEntityDbContextSource, IDisposable
{
    /// <summary>
    /// How many snapshots before the current one are kept for sure, so that work on their types finds its model whatever the garbage collector
    /// does: three publishes while a request is under way. Beyond that a snapshot lives as long as a context of it does.
    /// </summary>
    internal const int Kept = 3;

    // EF's cache of the dynamic context (models, compiled queries): the package's own, so a new snapshot can empty it. EF would keep every model
    // until its size limit is reached, and a model of a hundred columns is about a megabyte.
    private readonly MemoryCache _cache = new(new MemoryCacheOptions { SizeLimit = 10240 });
    private readonly Lock _gate = new();
    private readonly List<DynamicModelSnapshot> _kept = [];
    private readonly List<WeakReference<DynamicModelSnapshot>> _earlier = [];
    private volatile DynamicModelSnapshot _current = DynamicModelSnapshot.Empty;

    /// <summary>The snapshot new work begins with.</summary>
    public DynamicModelSnapshot Current => _current;

    /// <summary>
    /// Makes <paramref name="snapshot"/> the current one: its record types name their members by its current versions from now on. Contexts in use
    /// keep their snapshot and their model.
    /// </summary>
    internal void Use(DynamicModelSnapshot snapshot)
    {
        lock (_gate)
        {
            if (!ReferenceEquals(_current, snapshot))
            {
                _kept.Remove(snapshot);
                _kept.Add(_current);
                if (_kept.Count > Kept)
                {
                    _earlier.Add(new(_kept[0]));
                    _kept.RemoveAt(0);
                }
            }

            _earlier.RemoveAll(e => !e.TryGetTarget(out var alive) || ReferenceEquals(alive, snapshot));
            _current = snapshot;
            // inside: of two calls at once the one that is the current snapshot in the end also names the members last
            foreach (var set in snapshot.Sets)
            {
                DynamicRecord.Describe(set, current: true);
            }
        }

        // every entry belongs to a snapshot before; the model of the current one is built again when it is asked for. A context of an earlier
        // snapshot that is still at work puts its model back: at most one model per snapshot in use, until the next call here.
        _cache.Clear();
    }

    /// <summary>
    /// A context for <paramref name="snapshot"/> on the connection of the scope's app context, with the scope's interceptors. The caller disposes it,
    /// and puts it into a transaction of the app's context that is already open (<see cref="CoworkeeInterceptors.UseConnectionOf"/>).
    /// </summary>
    internal DynamicEntitiesDbContext Create(IServiceProvider services, DynamicModelSnapshot snapshot)
    {
        // one cache, so one internal service provider of EF for all contexts of the host: no warning of EF is switched off for it
        var options = new DbContextOptionsBuilder<DynamicEntitiesDbContext>();
        options.UseConnectionOf(services.GetRequiredService<CoworkeeDbContext>())
            .UseApplicationServiceProvider(services)
            .UseMemoryCache(_cache)
            .ReplaceService<IModelCacheKeyFactory, DynamicModelCacheKeyFactory>()
            .AddCoworkeeInterceptors(services);
        services.GetService<DynamicContextTuning>()?.Apply(options);
        return new DynamicEntitiesDbContext(options.Options, services.GetRequiredService<ICurrentUser>(), snapshot);
    }

    /// <exception cref="DynamicSchemaChangedException">No snapshot this host still has knows the type.</exception>
    public DbContext? For(IServiceProvider services, Type entityType)
    {
        if (entityType.IsAbstract || !typeof(DynamicRecord).IsAssignableFrom(entityType))
        {
            return null;
        }

        // a type several snapshots have stays with the context that had it first
        var opened = services.GetRequiredService<DynamicScope>().Contexts;
        if (opened.FirstOrDefault(c => c.Snapshot.Find(entityType) is not null) is { } context)
        {
            return context;
        }

        opened.Add(context = Create(services, Owner(entityType) ?? throw new DynamicSchemaChangedException()));
        return context;
    }

    public IEnumerable<DbContext> Opened(IServiceProvider services) => services.GetRequiredService<DynamicScope>().Contexts;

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
            return _kept.LastOrDefault(s => s.Find(type) is not null)
                ?? _earlier.Select(e => e.TryGetTarget(out var snapshot) ? snapshot : null).FirstOrDefault(s => s?.Find(type) is not null);
        }
    }
}

/// <summary>The dynamic contexts of one scope, one per snapshot it worked with.</summary>
internal sealed class DynamicScope : IDisposable
{
    public List<DynamicEntitiesDbContext> Contexts { get; } = [];

    public void Dispose()
    {
        Contexts.ForEach(c => c.Dispose());
        Contexts.Clear();
    }
}

/// <summary>
/// For tests that start many hosts in one process: each host has its cache and so its service provider of EF, and EF counts them per process.
/// Registered with the host's services, so no context is made without it.
/// </summary>
internal sealed record DynamicContextTuning(Action<DbContextOptionsBuilder> Apply);
