using Coworkee.Application;
using Coworkee.Core.Security;
using Coworkee.Infrastructure.DataProtection;
using Coworkee.Infrastructure.Locking;
using Coworkee.Infrastructure.Persistence.Interceptors;
using Coworkee.Infrastructure.Versioning;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.EntityFrameworkCore;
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
        // also without an external context: a package registers an IEntityDbContextSource for its own context
        services.TryAddSingleton<EntityDbContexts>();

        services.AddDbContext<TContext>((provider, options) =>
        {
            configure(provider, options);
            options.AddCoworkeeInterceptors(provider);
            if (provider.GetRequiredService<EntityDbContexts>() is { HasSources: true } contexts)
            {
                options.AddInterceptors(new PackageTransactions(provider, contexts));
            }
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
}
