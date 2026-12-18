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
    /// (<see cref="DynamicEntitiesClient"/>), the list of a set under /data/{Set} (key dynamic-list), the edit dialog (<see cref="DynamicEditDialog"/>),
    /// a menu entry per schema under "Data" and the sets as navigation and header entries (<c>dynamic-set:EntitySet</c>).
    /// </summary>
    public static IServiceCollection AddCoworkeeDynamicEntities(this IServiceCollection services, Uri baseAddress)
    {
        services.AddHttpClient<IDynamicEntitiesApi, DynamicEntitiesApi>(client => client.BaseAddress = baseAddress);
        services.AddSingleton<DynamicRowTypes>();
        services.AddScoped<DynamicSchemaStore>();
        services.AddScoped<DynamicEntitiesClient>();
        services.AddScoped<DynamicEditDialog>();
        services.AddSingleton(new CoworkeePage("dynamic-list", typeof(Pages.DynamicList), "data/{Set}"));
        // scoped, not a singleton as the fixed menus are: the entries come from the user's schemas
        services.AddScoped<INavigationContributor, DynamicNavigation>();
        services.AddScoped<DynamicNavigationTargets>();
        services.AddScoped<INavigationTargetProvider>(provider => provider.GetRequiredService<DynamicNavigationTargets>());
        return services;
    }
}
