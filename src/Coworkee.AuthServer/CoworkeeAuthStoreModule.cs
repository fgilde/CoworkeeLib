using Coworkee.Application.Messaging;
using Coworkee.Application.Retention;
using Coworkee.AspNetCore;
using Coworkee.AuthServer.External;
using Coworkee.Contracts.Configuration;
using Coworkee.Core.Modularity;
using Coworkee.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Coworkee.AuthServer;

/// <summary>The OpenIddict stores, wherever the database is used: the auth server and the API, which manages clients and revokes sessions.</summary>
public sealed class CoworkeeAuthStoreModule : CoworkeeModule, IWebModule
{
    public override void ConfigureServices(ModuleServiceContext context)
    {
        context.Services.AddSingleton<IModelContributor, AuthModelContributor>();
        context.Services.AddScoped<Application.Privacy.IPersonalDataContributor, AuthPersonalData>();
        AddClientAdministration(context.Services);
        context.Services.AddScoped<IInterceptor>(provider => new CacheTagInterceptor<SignInProvider>(provider.GetRequiredService<Microsoft.Extensions.Caching.Hybrid.HybridCache>(), ExternalSchemes.CacheTag));
        context.Services.AddScoped<Coworkee.Settings.ISettingWriteCheck, SignInMethodWriteCheck>();
        context.Services.AddScoped<Clients.HostAccess>();
        context.Services.AddRetentionTarget<AuthTokenRetention>();
        context.Services.AddRetentionTarget<Clients.DynamicClientRetention>();
        context.Services.AddSingleton<Coworkee.Domain.IRealtimeTopicMapper, Clients.ClientRealtimeSignals>();
        context.Services.AddSingleton<Coworkee.Settings.ISettingDefinitionContributor, Clients.ClientSettingDefinitions>();
        context.Services.AddScoped<Clients.ServiceClientRights>();
        context.Services.AddHttpClient(Clients.GetMcpOAuthHandler.HttpClientName);
        context.Services.AddScoped<Identity.Users.IUserSessionListener, Clients.SessionRevocation>();
        context.Services.AddOpenIddict()
            .AddCore(core => core.UseEntityFrameworkCore().UseDbContext<CoworkeeDbContext>().ReplaceDefaultEntities<Guid>());
        AddOpenIdConnectProviders(context.Services);
    }

    // here, not in the auth server: the API lists the provider types its admin page may add
    private static void AddOpenIdConnectProviders(IServiceCollection services)
    {
        foreach (var type in new[]
                 {
                     ExternalProviderType.OpenIdConnect, ExternalProviderType.Keycloak, ExternalProviderType.Microsoft, ExternalProviderType.EntraId,
                     ExternalProviderType.Google, ExternalProviderType.LinkedIn, ExternalProviderType.Auth0,
                 })
        {
            services.AddExternalSchemeHandler<OpenIdConnectHandler, OpenIdConnectOptions>(type, ExternalProviderPresets.ConfigureOpenIdConnect);
        }

        services.TryAddEnumerable(ServiceDescriptor.Singleton<IPostConfigureOptions<OpenIdConnectOptions>, OpenIdConnectPostConfigureOptions>());
    }

    public void ConfigureApplication(WebApplication app)
    {
        Clients.ClientEndpoints.Map(app);
        SignInProviderEndpoints.Map(app);
    }

    // only the handlers and validators of the client and sign-in provider pages: the account pages' validators need the auth server's options
    private static void AddClientAdministration(IServiceCollection services)
    {
        foreach (var type in new[] { typeof(Clients.ClientHandlers), typeof(Clients.ScopeHandlers), typeof(SignInProviderHandlers), typeof(Clients.GetMcpOAuthHandler) })
        {
            foreach (var contract in type.GetInterfaces().Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IHandler<,>)))
            {
                services.AddScoped(contract, type);
            }
        }

        services.AddValidatorsFromAssembly(typeof(CoworkeeAuthStoreModule).Assembly, ServiceLifetime.Scoped,
            result => result.ValidatorType.Namespace == typeof(Clients.ClientHandlers).Namespace || result.ValidatorType.Namespace == typeof(SignInProviderHandlers).Namespace,
            includeInternalTypes: true);
    }
}
