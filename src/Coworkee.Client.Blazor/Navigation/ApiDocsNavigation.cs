using System.Text.Json;
using Coworkee.Client.Blazor.Api;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Client.Blazor.Navigation;

/// <summary>
/// "API" leads to /api-docs, a page of the client (<see cref="Pages.DeveloperPortal"/>): the developer portal while that is on, else on to the
/// default reference UI. The entry shows while the API says this visitor may read the docs: they are on, and he holds the permission or they are
/// public (then also without a sign-in).
/// </summary>
internal sealed class ApiDocsNavigation : INavigationContributor
{
    public IEnumerable<CoworkeeNavItem> Items => [new("API", "/api-docs", MudBlazor.Icons.Material.Outlined.Api, Order: -20, Visible: VisibleAsync, FormerHrefs: ["/swagger"])];

    private static async Task<bool> VisibleAsync(IServiceProvider services)
    {
        if (services.GetService<ICoworkeeApi>() is not { } api)
        {
            return false;
        }

        try
        {
            return await api.GetApiDocsAsync() is { Url.Length: > 0 };
        }
        catch (Exception exception) when (exception is ApiException or HttpRequestException or JsonException)
        {
            return false;
        }
    }
}
