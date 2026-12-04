using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.AspNetCore;
using Coworkee.AspNetCore.Http;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Workflows;
using Coworkee.Core.Modularity;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Workflows.Elsa.Activities;
using Coworkee.Workflows.Elsa.Scheduling;
using Coworkee.Workflows.Elsa.Signals;
using Coworkee.Workflows.Elsa.Switches;
using Elsa.Extensions;
using Elsa.Persistence.EFCore;
using Elsa.Persistence.EFCore.Extensions;
using Elsa.Persistence.EFCore.Modules.Management;
using Elsa.Persistence.EFCore.Modules.Runtime;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Coworkee.Workflows.Elsa;

/// <summary>
/// Elsa Workflows 3 inside the app: its tables in the app's database, its API under /api/elsa for users with
/// <see cref="ElsaPermissions.Manage"/>, Coworkee activities and triggers from workflow transitions, decisions and watched entities.
/// </summary>
[DependsOn(typeof(CoworkeeWorkflowsModule))]
public sealed class CoworkeeWorkflowsElsaModule : CoworkeeModule, IWebModule
{
    public const string RoutePrefix = "api/elsa";

    public override void ConfigureServices(ModuleServiceContext context)
    {
        var services = context.Services;
        var provider = DatabaseProviders.Normalize(context.Configuration[DatabaseOptions.ProviderKey]);
        services.AddCoworkeeElsa(_ => { });
        services.AddMessagingFromAssembly(typeof(CoworkeeWorkflowsElsaModule).Assembly);
        services.AddSingleton<IPermissionDefinitionContributor, ElsaPermissionDefinitions>();
        services.AddScoped<Infrastructure.Changes.IEntityChangeSink, ElsaChangeSink>();
        services.AddScoped<IWorkflowSignals, WorkflowSignals>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<Realtime.Watch.IRealtimeWatchListener, ElsaWatchListener>());
        services.AddSingleton<ElsaWorkflowSwitches>();
        services.AddSingleton<ElsaScheduler>();
        services.AddScoped<ElsaScheduleJob>();
        services.AddHttpClient(QueryOData.HttpClientName, (sp, http) =>
        {
            var section = sp.GetRequiredService<IConfiguration>().GetSection(ElsaWorkflowOptions.Section);
            http.BaseAddress = new Uri(section["ApiUrl"] is { Length: > 0 } url ? url.TrimEnd('/') + "/" : "http://localhost/");
            if (section["ApiKey"] is { Length: > 0 } key)
            {
                http.DefaultRequestHeaders.Authorization = new("Bearer", key);
            }
        });

        // Elsa's endpoints belong to Elsa Studio, not to the app's OpenAPI documents and SDKs
        services.PostConfigureAll<Microsoft.AspNetCore.OpenApi.OpenApiOptions>(options =>
        {
            var included = options.ShouldInclude;
            options.ShouldInclude = description => !(description.RelativePath ?? "").StartsWith(RoutePrefix + "/", StringComparison.OrdinalIgnoreCase) && included(description);
        });

        // the gate in ConfigureApplication lets only users with the permission reach the API, which then trusts them fully
        global::Elsa.EndpointSecurityOptions.DisableSecurity();
        services.AddElsa(elsa =>
        {
            elsa.UseWorkflowManagement(management => management.UseEntityFrameworkCore(ef => UseDatabase(ef, provider)));
            elsa.UseWorkflowRuntime(runtime =>
            {
                runtime.UseEntityFrameworkCore(ef => UseDatabase(ef, provider));
                // the app's lock instead of Elsa's file lock under App_Data/locks: works with a read-only content root and across replicas
                runtime.DistributedLockProvider = sp => new ElsaLockProvider(sp.GetRequiredService<Application.IDistributedLock>());
            });
            elsa.UseWorkflowsApi();
            // Delay, Timer, Cron and StartAt run as jobs of the app's Hangfire: once, whichever instance schedules them
            elsa.UseScheduling(scheduling => scheduling.WorkflowScheduler = sp => sp.GetRequiredService<ElsaScheduler>());
            elsa.AddActivitiesFrom<CoworkeeWorkflowsElsaModule>();
        });
        services.AddSingleton<global::Elsa.Common.ISystemClock>(sp => new ElsaClock(sp.GetRequiredService<TimeProvider>()));
        services.AddNotificationHandler<WorkflowSwitchRecorder>();
        services.AddStartupTask<ElsaTenantWaits>();
        SwitchProviders(services);
    }

    // every workflow provider hands switched-off definitions over unpublished, so they stay off after a restart; C# workflows keep their stored publication;
    // every run stamps the instance with the authenticated actor; the app's stimuli that met no wait stay queued only for waits that began before them
    private static void SwitchProviders(IServiceCollection services)
    {
        Decorate<global::Elsa.Workflows.Runtime.IWorkflowsProvider>(services, (sp, inner) => new SwitchedWorkflowsProvider(inner, sp.GetRequiredService<ElsaWorkflowSwitches>()));
        Decorate<global::Elsa.Workflows.Management.IWorkflowMaterializer>(services, (_, inner) => new StoredPublicationMaterializer(inner));
        Decorate<global::Elsa.Workflows.IWorkflowExecutionPipeline>(services, (_, inner) => ElsaIdentity.Use(inner));
        Decorate<global::Elsa.Workflows.Runtime.IBookmarkQueue>(services, (sp, inner) => new ElsaBookmarkQueue(inner, sp.GetRequiredService<global::Elsa.Common.ISystemClock>()));
        Decorate<global::Elsa.Workflows.Runtime.IWorkflowResumer>(services, (sp, inner) => new ElsaQueuedStimulusResumer(inner, sp.GetRequiredService<global::Elsa.Workflows.Runtime.IBookmarkStore>()));
        Decorate<global::Elsa.Workflows.Runtime.IBookmarkQueueProcessor>(services, (sp, inner) => new ElsaBookmarkQueueProcessor(inner,
            sp.GetRequiredService<global::Elsa.Workflows.Runtime.IBookmarkQueueStore>(), sp.GetRequiredService<global::Elsa.Common.ISystemClock>()));
    }

    private static void Decorate<TService>(IServiceCollection services, Func<IServiceProvider, TService, TService> decorate)
        where TService : class
    {
        foreach (var descriptor in services.Where(d => d.ServiceType == typeof(TService)).ToList())
        {
            var index = services.IndexOf(descriptor);
            services[index] = new ServiceDescriptor(typeof(TService), sp => decorate(sp, (TService)(descriptor.ImplementationInstance
                ?? descriptor.ImplementationFactory?.Invoke(sp)
                ?? ActivatorUtilities.CreateInstance(sp, descriptor.ImplementationType!))), descriptor.Lifetime);
        }
    }

    public void ConfigureApplication(WebApplication app)
    {
        app.UseWhen(context => context.Request.Path.StartsWithSegments("/" + RoutePrefix), gate => gate.Use(ElsaGate.InvokeAsync));
        // FastEndpoints under Elsa's API switches FluentValidation to camelCase property names for every validator of the app ("brand.Name")
        var (names, displayNames) = (ValidatorOptions.Global.PropertyNameResolver, ValidatorOptions.Global.DisplayNameResolver);
        app.UseWorkflowsApi(RoutePrefix);
        (ValidatorOptions.Global.PropertyNameResolver, ValidatorOptions.Global.DisplayNameResolver) = (names, displayNames);
        var api = app.MapCoworkeeApi("/api/v1/workflows/elsa").WithTags("Workflows").RequireAuthorization();
        api.MapGet("/studio", async (IConfiguration configuration, IPermissionChecker permissions, IServiceProvider services, CancellationToken ct) =>
            !await permissions.IsGrantedAsync(ElsaPermissions.Manage, ct) || !await ElsaHost.IsHostAsync(services, ct) ? Results.Forbid()
            : configuration[$"{ElsaWorkflowOptions.Section}:StudioUrl"] is { Length: > 0 } url ? Results.Redirect(url)
            : Results.NotFound());
        api.MapGet("/definitions", (IDispatcher d, CancellationToken ct) => d.SendAsync(new GetElsaWorkflowsQuery(), ct).ToHttpResult());
        api.MapPut("/definitions/{definitionId}/enabled", (string definitionId, ElsaWorkflowSwitchRequest body, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new SwitchElsaWorkflowCommand(definitionId, body.Enabled), ct).ToHttpResult());
    }

    // same database as the app; Elsa keeps its own tables and migrations
    private static void UseDatabase<TFeature, TDbContext>(PersistenceFeatureBase<TFeature, TDbContext> feature, string provider)
        where TDbContext : ElsaDbContextBase
        where TFeature : PersistenceFeatureBase<TFeature, TDbContext>
    {
        Func<IServiceProvider, string> connectionString = ConnectionString;
        _ = provider switch
        {
            DatabaseProviders.SqlServer => feature.UseSqlServer(connectionString),
            DatabaseProviders.Sqlite => feature.UseSqlite(connectionString),
            _ => feature.UsePostgreSql(connectionString),
        };
    }

    private static string ConnectionString(IServiceProvider services)
    {
        if (services.GetRequiredService<IConfiguration>()[$"{ElsaWorkflowOptions.Section}:ConnectionString"] is { Length: > 0 } own)
        {
            return own;
        }

        using var scope = services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>().Database.GetConnectionString()!;
    }
}
