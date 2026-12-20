using Coworkee.Client.Blazor.DynamicEntities.Api;
using Coworkee.Client.Blazor.DynamicEntities.Components;
using Coworkee.Client.Blazor.DynamicEntities.Navigation;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Client.Blazor.DynamicEntities.Runtime;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Client.Blazor.DynamicEntities;

public static class DynamicEntitiesClientExtensions
{
    /// <summary>
    /// Dynamic entities: the API client, the schemas the user may see (<see cref="DynamicSchemaStore"/>, live), the row types of their records
    /// (<see cref="DynamicEntitiesClient"/>), the list of a set under /data/{Set} (key dynamic-list), a record under /data/{Set}/{Id} (key dynamic-record), the edit dialog (<see cref="DynamicEditDialog"/>),
    /// a menu entry per schema under "Data", the sets as navigation and header entries (<c>dynamic-set:EntitySet</c>), and for administrators
    /// the schemas under /admin/schemas (keys dynamic-schemas and dynamic-schema) the value lists and constants under /admin/value-lists, the mappings under /admin/mappings
    /// (key dynamic-value-lists). Call it after <c>AddCoworkeeClient</c>: the facets of value list properties show the titles of the values.
    /// </summary>
    public static IServiceCollection AddCoworkeeDynamicEntities(this IServiceCollection services, Uri baseAddress)
    {
        services.AddHttpClient<IDynamicEntitiesApi, DynamicEntitiesApi>(client => client.BaseAddress = baseAddress);
        services.AddSingleton<DynamicRowTypes>();
        services.AddScoped<DynamicSchemaStore>();
        services.AddScoped<DynamicEntitiesClient>();
        services.AddScoped<DynamicEditDialog>();
        services.AddScoped<ReferenceTitles>();
        services.AddScoped<DynamicRaise>();
        services.AddSingleton(new CoworkeePage("dynamic-list", typeof(Pages.DynamicList), "data/{Set}"));
        services.AddSingleton(new CoworkeePage("dynamic-record", typeof(Pages.DynamicDetail), "data/{Set}/{Id:guid}"));
        // scoped, not a singleton as the fixed menus are: the entries come from the user's schemas
        services.AddScoped<INavigationContributor, DynamicNavigation>();
        services.AddScoped<DynamicNavigationTargets>();
        services.AddSingleton(new CoworkeePage("dynamic-schemas", typeof(Pages.Admin.Schemas), "admin/schemas"));
        services.AddSingleton(new CoworkeePage("dynamic-schema", typeof(Pages.Admin.SchemaEditor), "admin/schemas/{Key}"));
        services.AddSingleton<INavigationContributor, DynamicAdminNavigation>();
        services.AddScoped<INavigationTargetProvider>(provider => provider.GetRequiredService<DynamicNavigationTargets>());
        services.AddSingleton(new CoworkeePage("dynamic-value-lists", typeof(Pages.Admin.ValueLists), "admin/value-lists"));
        services.AddSingleton(new CoworkeePage("dynamic-mappings", typeof(Pages.Admin.Mappings), "admin/mappings"));
        // the facets of value list properties show the titles of the values (after AddCoworkeeClient, which brings the options)
        if (services.LastOrDefault(d => d.ServiceType == typeof(CoworkeeClientOptions))?.ImplementationInstance is CoworkeeClientOptions options)
        {
            options.ValueRenderers.Add(Contracts.DynamicEntities.DynamicEntitiesTopics.ValueDisplay, context => builder =>
            {
                builder.OpenComponent<DynamicValueTitle>(0);
                builder.AddComponentParameter(1, nameof(DynamicValueTitle.Value), context.Value);
                builder.AddComponentParameter(2, nameof(DynamicValueTitle.Label), context.Label);
                builder.CloseComponent();
            });
        }

        return services;
    }
}
