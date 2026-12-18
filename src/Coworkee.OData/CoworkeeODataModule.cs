using Coworkee.Application;
using Coworkee.Application.Messaging;
using Coworkee.AspNetCore;
using Coworkee.Core.Modularity;
using Coworkee.OData.ClientEntities;
using Coworkee.OData.Transfer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.OData;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.OData.Edm;
using Nextended.Core.Facets;

namespace Coworkee.OData;

[DependsOn(typeof(CoworkeeApplicationModule), typeof(Coworkee.BackgroundJobs.CoworkeeBackgroundJobsModule))]
public sealed class CoworkeeODataModule : CoworkeeModule, IWebModule
{
    public const string RoutePrefix = "odata";

    public override void ConfigureServices(ModuleServiceContext context)
    {
        var services = context.Services;
        var registry = services.Registry();
        services.AddMessagingFromAssembly(typeof(CoworkeeODataModule).Assembly);
        services.AddSingleton<Computed.ODataComputedProperties>();
        services.AddSingleton<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor, Computed.ComputedQueryRoots>();
        services.Routes();
        services.AddSingleton<ODataModels>();
        // per resolve: the model of the registry's version (a set added or replaced at runtime builds it again)
        services.AddTransient<IEdmModel>(sp => sp.GetRequiredService<ODataModels>().Of((string?)null));
        // for singletons: a model they keep would be the one of the sets at their first use
        services.AddSingleton<Func<IEdmModel>>(sp => () => sp.GetRequiredService<ODataModels>().Of((string?)null));
        services.AddScoped<IODataQueries, ODataQueries>();
        services.AddMemoryCache(); // the sizes of the visible rows (ODataPipeline)
        services.AddSingleton<Microsoft.Extensions.Options.IConfigureOptions<ODataOptions>, Computed.ODataRoute>();
        services.AddSingleton<ODataRuntimeSets>();
        services.AddSingleton<Microsoft.AspNetCore.Mvc.Infrastructure.IActionDescriptorChangeProvider>(sp => sp.GetRequiredService<ODataRuntimeSets>());
        services.AddTransient<IFacetBuilder>(sp => new FacetBuilder(sp.GetRequiredService<IServiceScopeFactory>(), FacetLiterals.Options(), new FacetLiterals()));
        services.AddOptions<CoworkeeODataOptions>().Bind(context.Configuration.GetSection(CoworkeeODataOptions.Section))
            .Validate(o => o.MaxNodeCount >= 1, "Coworkee:OData:MaxNodeCount is at least 1.")
            .Validate(o => o.MaxAnyAllExpressionDepth >= 1, "Coworkee:OData:MaxAnyAllExpressionDepth is at least 1.")
            .Validate(o => o.MaxOrderByNodeCount >= 1, "Coworkee:OData:MaxOrderByNodeCount is at least 1.")
            .Validate(o => o.MaxExpansionDepth >= 0, "Coworkee:OData:MaxExpansionDepth is at least 0.")
            .Validate(o => o.FacetRowLimit >= 0, "Coworkee:OData:FacetRowLimit is at least 0.")
            .Validate(o => o.KeyedRowLimit >= 0, "Coworkee:OData:KeyedRowLimit is at least 0.")
            .Validate(o => o.MaxFacetRows >= 0, "Coworkee:OData:MaxFacetRows is at least 0.")
            .ValidateOnStart();
        services.AddDataTransfer();
        services.Configure<ClientEntityOptions>(context.Configuration.GetSection(ClientEntityOptions.Section));
        services.AddSingleton<Microsoft.Extensions.Options.IPostConfigureOptions<ClientEntityOptions>, ServiceClientEntities>();
        services.AddSingleton<Coworkee.Infrastructure.Persistence.IModelContributor, DataFilters.DataFilterModelContributor>();
        services.AddSingleton<Coworkee.Application.Authorization.IPermissionDefinitionContributor, DataFilters.DataFilterPermissionDefinitions>();
        services.AddSingleton<DataFilters.DataFilterCache>();
        services.AddScoped<DataFilters.DataFilterResolver>();
        // the identity module replaces it with the administrator's reach
        services.TryAddSingleton<Coworkee.Application.Groups.IDataFilterReach, DataFilters.TenantWideDataFilterReach>();
        services.AddScoped<ClientEntities.IClientEntityPartitionPart, DataFilters.DataFilterPartitionPart>();
        services.AddScoped(typeof(IODataEntityFilter<>), typeof(DataFilters.DataFilterEntityFilter<>));
        services.AddScoped<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor, DataFilters.DataFilterCacheInterceptor>();
        services.AddScoped<ClientEntityChangeLog>();
        services.AddScoped<IClientEntityChangeLog>(sp => sp.GetRequiredService<ClientEntityChangeLog>());
        services.AddSingleton<Coworkee.Infrastructure.Persistence.IModelContributor, ClientEntityTouchModel>();
        Coworkee.BackgroundJobs.RecurringJobExtensions.AddRecurringJob<ClientEntityTouchCleanup>(services, ClientEntityTouchCleanup.Id, ClientEntityTouchCleanup.Cron);
        services.AddSingleton<Microsoft.Extensions.Options.IPostConfigureOptions<ODataOptions>, ODataQueryLimits>();
        services.AddSingleton<Microsoft.AspNetCore.Mvc.ApplicationModels.IApplicationModelProvider>(provider =>
            new EntityODataControllerNameProvider(registry, provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<CoworkeeODataOptions>>().Value));
        services.AddControllers()
            .ConfigureApplicationPartManager(parts => parts.FeatureProviders.Add(new EntityODataControllerFeatureProvider(registry)))
            .AddOData();
    }

    public void ConfigureApplication(WebApplication app)
    {
        app.MapControllers();
        app.MapDataTransferEndpoints();
        app.MapClientEntityEndpoints();
        DataFilters.DataFilterEndpoints.MapDataFilterEndpoints(app);
        GlobalSearch.GlobalSearchEndpoints.MapGlobalSearchEndpoints(app);
    }
}
