using Coworkee.Client.Blazor.DynamicEntities.Api;
using Coworkee.Client.Blazor.DynamicEntities.Runtime;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Client.Blazor.DynamicEntities;

public static class DynamicEntitiesClientExtensions
{
    /// <summary>
    /// Dynamic entities: the API client, the schemas the user may see (<see cref="DynamicSchemaStore"/>, live) and the row types of their records
    /// (<see cref="DynamicEntitiesClient"/>).
    /// </summary>
    public static IServiceCollection AddCoworkeeDynamicEntities(this IServiceCollection services, Uri baseAddress)
    {
        services.AddHttpClient<IDynamicEntitiesApi, DynamicEntitiesApi>(client => client.BaseAddress = baseAddress);
        services.AddSingleton<DynamicRowTypes>();
        services.AddScoped<DynamicSchemaStore>();
        services.AddScoped<DynamicEntitiesClient>();
        return services;
    }
}
