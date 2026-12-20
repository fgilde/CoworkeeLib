using Coworkee.Contracts.Configuration;
using Coworkee.Infrastructure.Persistence.Interceptors;
using Coworkee.Infrastructure.Versioning;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Infrastructure.Persistence;

/// <summary>
/// What a second <see cref="CoworkeeDbContext"/> of a scope needs to save like the app's context: the context of a package, on the app's connection, known
/// to the library through an <see cref="IEntityDbContextSource"/>. Its model maps the library's tables with <see cref="MapCoworkeeTables"/>.
/// </summary>
public static class CoworkeeInterceptors
{
    /// <summary>
    /// The interceptors of the app's context, in their order, from the scope <paramref name="provider"/>: tenant, audit fields, soft delete, audit trail,
    /// snapshots, outbox and the change sinks. They are the scope's instances: the sinks release what a package context saved when the transaction of the
    /// app's context commits, and drop it when it rolls back.
    /// </summary>
    public static DbContextOptionsBuilder AddCoworkeeInterceptors(this DbContextOptionsBuilder options, IServiceProvider provider)
    {
        options.AddInterceptors(provider.GetServices<IPreparingInterceptor>());
        options.AddInterceptors(
            provider.GetRequiredService<SoftDeleteInterceptor>(),
            provider.GetRequiredService<AuditablePropertiesInterceptor>(),
            provider.GetRequiredService<MultiTenantInterceptor>(),
            provider.GetRequiredService<Changes.EntityChangeCollector>(),
            provider.GetRequiredService<SnapshotInterceptor>(),
            provider.GetRequiredService<OutboxInterceptor>());
        options.AddInterceptors(provider.GetServices<IInterceptor>());

        // last: the sinks get the changes of the one scan with what every other interceptor did to the entries
        options.AddInterceptors(provider.GetRequiredService<Changes.EntityChangeSinks>());
        return options;
    }

    /// <summary>
    /// The provider of <paramref name="app"/> on its connection, for a context of the same scope. The library puts a context its
    /// <see cref="IEntityDbContextSource"/> names into the transaction of <paramref name="app"/> when one begins, when the unit of work saves and when
    /// <c>DbContextFor</c> hands it out; a context used before any of these inside a transaction that is already open joins it itself:
    /// <c>Database.UseTransaction(app.Database.CurrentTransaction?.GetDbTransaction())</c>.
    /// </summary>
    /// <remarks>
    /// One connection for both: a query of one context cannot be enumerated while the other runs a command. Transactions begin on
    /// <paramref name="app"/> only (never on the context built here, <paramref name="app"/> would not know of it), without an ambient
    /// <c>TransactionScope</c> and without an execution strategy that retries. Only the provider and the connection are taken over: what the app set in
    /// its own provider options (NodaTime, NetTopologySuite, command timeout, split queries, ...) is set again by the caller where its model needs it.
    /// </remarks>
    public static DbContextOptionsBuilder UseConnectionOf(this DbContextOptionsBuilder options, CoworkeeDbContext app)
    {
        var connection = app.Database.GetDbConnection();
        return app.Database.Provider() switch
        {
            DatabaseProviders.SqlServer => options.UseSqlServer(connection),
            DatabaseProviders.Sqlite => options.UseSqlite(connection).ConfigureWarnings(w => w.Ignore(SqliteEventId.SchemaConfiguredWarning)),
            _ => options.UseNpgsql(connection),
        };
    }

    /// <summary>
    /// Maps the library's own tables (audit trail, snapshots, outbox, ...) as the app's context has them and keeps them out of this context's DDL: the saves
    /// of a package context write their audit entries, snapshots and outbox messages through the context that saves. Call it in <c>OnModelCreating</c>
    /// before the base, with no <see cref="IModelContributor"/> of the app handed to the base constructor.
    /// </summary>
    public static ModelBuilder MapCoworkeeTables(this ModelBuilder modelBuilder)
    {
        var own = modelBuilder.Model.GetEntityTypes().ToHashSet();
        new CoworkeeModelContributor().Apply(modelBuilder);
        foreach (var entityType in modelBuilder.Model.GetEntityTypes().Where(t => !own.Contains(t) && !t.IsOwned()))
        {
            entityType.SetIsTableExcludedFromMigrations(true);
        }

        return modelBuilder;
    }
}
