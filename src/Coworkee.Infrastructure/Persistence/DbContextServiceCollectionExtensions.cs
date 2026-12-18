using Coworkee.Application;
using Coworkee.Core.Security;
using Coworkee.Infrastructure.DataProtection;
using Coworkee.Infrastructure.Locking;
using Coworkee.Infrastructure.Persistence.Interceptors;
using Coworkee.Infrastructure.Versioning;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Coworkee.Infrastructure.Persistence;

public static class DbContextServiceCollectionExtensions
{
    public static IServiceCollection AddCoworkeeDbContext<TContext>(this IServiceCollection services, Action<IServiceProvider, DbContextOptionsBuilder> configure)
        where TContext : CoworkeeDbContext
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddScoped<ICurrentUser, AnonymousCurrentUser>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IModelContributor, CoworkeeModelContributor>());
        services.AddScoped<SoftDeleteInterceptor>();
        services.AddScoped<AuditablePropertiesInterceptor>();
        services.AddScoped<MultiTenantInterceptor>();
        services.AddOptions();
        services.AddScoped<Changes.EntityChangeCollector>();
        services.AddScoped<Changes.EntityChangeSinks>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<Changes.IEntityChangeSink, Changes.AuditTrailSink>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<Changes.IEntityChangeSink, Changes.PublishChangesSink>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<Changes.IEntityChangeSink, Changes.EntityEventsSink>());
        services.TryAddSingleton<Changes.EntityEvents>();
        services.TryAddSingleton<Application.Events.IEntityEvents>(provider => provider.GetRequiredService<Changes.EntityEvents>());
        services.AddScoped<SnapshotInterceptor>();
        services.AddScoped<OutboxInterceptor>();

        services.AddDbContext<TContext>((provider, options) =>
        {
            configure(provider, options);
            options.AddCoworkeeInterceptors(provider);
        });
        services.AddScoped<CoworkeeDbContext>(provider => provider.GetRequiredService<TContext>());
        services.TryAddSingleton<IDistributedLock, DatabaseDistributedLock>();
        services.TryAddScoped<Tokens.IAccessTokens, Tokens.AccessTokens>();
        services.TryAddScoped<Privacy.PersonalDataReferences>();
        services.TryAddSingleton<DbXmlRepository>();
        services.TryAddSingleton<IVersionedTypeRegistry, VersionedTypeRegistry>();
        SharedApplicationName.Add(services);
        services.AddSingleton<IConfigureOptions<KeyManagementOptions>>(provider =>
            new ConfigureOptions<KeyManagementOptions>(options => options.XmlRepository = provider.GetRequiredService<DbXmlRepository>()));
        services.AddScoped<IUnitOfWork>(provider => new CoworkeeUnitOfWork(provider, provider.GetRequiredService<TContext>()));
        return services;
    }

    /// <summary>
    /// The interceptors of the app's context, in their order, from the scope <paramref name="provider"/>: for a second <see cref="CoworkeeDbContext"/> of
    /// the same scope (a package's context on the app's connection) whose saves get tenant, audit fields, audit trail, snapshots, outbox and the change sinks.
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
}
