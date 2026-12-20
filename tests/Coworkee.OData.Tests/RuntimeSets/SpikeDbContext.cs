using System.Data.Common;
using Coworkee.Contracts.Configuration;
using Coworkee.Core.Security;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.OData.Tests.RuntimeSets;

/// <summary>One published shape of the spike's schema: its number, the emitted type and the columns the type has.</summary>
internal sealed record SpikeGeneration(int Number, Type Type, IReadOnlyList<(string Name, Type Type)> Properties);

/// <summary>
/// The context of the emitted types: a <see cref="CoworkeeDbContext"/> (tenant and soft-delete filters, the same interceptors) on the connection of the
/// app's context. Its model has the type of one generation as <c>dyn.SpikeMoves</c> and the library's own tables the save pipeline writes (audit
/// trail, outbox, snapshots), which stay out of its DDL.
/// </summary>
public sealed class SpikeDbContext : CoworkeeDbContext
{
    public const string Schema = "dyn";

    private readonly SpikeGeneration? _generation;

    internal SpikeDbContext(DbContextOptions<SpikeDbContext> options, ICurrentUser currentUser, SpikeGeneration? generation)
        : base(options, currentUser, []) => _generation = generation;

    internal SpikeGeneration? Generation => _generation;

    /// <summary>The table of the set: SQLite has no schemas.</summary>
    public static (string Name, string? Schema) Table(string provider) =>
        provider == DatabaseProviders.Sqlite ? ($"{Schema}_{SpikeSets.EntitySet}", null) : (SpikeSets.EntitySet, Schema);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        if (_generation is not null)
        {
            // before the base: it gives every entity type of the model the tenant and soft-delete filters
            var (table, schema) = Table(Database.Provider());
            var entity = modelBuilder.Entity(_generation.Type);
            entity.ToTable(table, schema);
            foreach (var (name, clr) in _generation.Properties.Where(p => (Nullable.GetUnderlyingType(p.Type) ?? p.Type) == typeof(decimal)))
            {
                entity.Property(clr, name).HasPrecision(18, 4);
            }
        }

        // the library's tables the save pipeline writes, out of this context's DDL
        modelBuilder.MapCoworkeeTables();
        base.OnModelCreating(modelBuilder);
    }
}

/// <summary>One model per emitted type: the type is the shape, a context of another generation gets another model.</summary>
internal sealed class SpikeModelKey : IModelCacheKeyFactory
{
    public object Create(DbContext context, bool designTime) => (context.GetType(), (context as SpikeDbContext)?.Generation?.Type, designTime);
}

/// <summary>
/// The spike contexts of one scope, one per generation asked for: a request that started on the type of an older generation keeps a context whose model
/// has that type. They share the connection of the app's context; the library puts them into its transaction, also one that begins after they were opened.
/// </summary>
internal sealed class SpikeContexts(IServiceProvider services, SpikeEfCache cache) : IDisposable
{
    private readonly Dictionary<Type, SpikeDbContext> _opened = [];

    public IEnumerable<DbContext> Opened => _opened.Values;

    public SpikeDbContext Get(SpikeGeneration generation)
    {
        if (_opened.TryGetValue(generation.Type, out var context))
        {
            return context;
        }

        var app = services.GetRequiredService<CoworkeeDbContext>();
        var options = new DbContextOptionsBuilder<SpikeDbContext>();
        options.UseConnectionOf(app)
            .UseApplicationServiceProvider(services)
            .UseMemoryCache(cache.Cache)
            .ReplaceService<IModelCacheKeyFactory, SpikeModelKey>()
            .ConfigureWarnings(w => w.Ignore(CoreEventId.ManyServiceProvidersCreatedWarning, SqliteEventId.SchemaConfiguredWarning))
            .AddCoworkeeInterceptors(services);
        context = new SpikeDbContext(options.Options, services.GetRequiredService<ICurrentUser>(), generation);
        if (app.Database.CurrentTransaction is { } transaction)
        {
            context.Database.UseTransaction(transaction.GetDbTransaction());
        }

        return _opened[generation.Type] = context;
    }

    public void Dispose()
    {
        foreach (var context in _opened.Values)
        {
            context.Dispose();
        }
    }
}

/// <summary>Answers <c>DbContextFor</c> for emitted types, with the context of the generation that has the type.</summary>
internal sealed class SpikeSource(SpikeSets sets) : IEntityDbContextSource
{
    public DbContext? For(IServiceProvider services, Type entityType) =>
        sets.Find(entityType) is { } generation ? services.GetRequiredService<SpikeContexts>().Get(generation) : null;

    public IEnumerable<DbContext> Opened(IServiceProvider services) => services.GetRequiredService<SpikeContexts>().Opened;
}

/// <summary>
/// EF's cache of the spike context (models, compiled queries), one per host instead of EF's own: a publish empties it. Every entry is of a generation
/// before, and EF would keep them until its size limit is reached (a model of a hundred columns is about a megabyte).
/// </summary>
internal sealed class SpikeEfCache : IDisposable
{
    public Microsoft.Extensions.Caching.Memory.MemoryCache Cache { get; } = new(new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions { SizeLimit = 10240 });

    public void Dispose() => Cache.Dispose();
}
