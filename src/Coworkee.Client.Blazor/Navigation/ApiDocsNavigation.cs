using System.Text.Json;
using Coworkee.Client.Blazor.Api;
using Coworkee.Contracts.ApiDocs;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Webhooks;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;

namespace Coworkee.Client.Blazor.Navigation;

/// <summary>
/// The group "API" (<see cref="NavigationGroups.Api"/>). Overview (the developer portal, <see cref="Pages.DeveloperPortal"/>), Reference (the default
/// reference UI, a page of the server) and SDKs show while the API says this visitor may read the docs (on, and he holds the permission or they are
/// public, then also without a sign-in) and the developer page is on; Overview and SDKs also need the portal. API keys, Webhooks and MCP follow their
/// permissions and pages, Web components shows while the API serves widgets.
/// </summary>
internal sealed class ApiDocsNavigation : INavigationContributor
{
    private const string Group = NavigationGroups.Api;

    // the docs as the API last answered: Overview's visibility asks, the entries after it read the answer (the menu asks them in order, one after the other)
    private ApiDocsDto? _docs;

    public IEnumerable<CoworkeeNavItem> Items
    {
        get
        {
            // a saved arrangement or a Hide of the former single entry /api-docs applies to Overview
            yield return new("Overview", "/developer", Icons.Material.Outlined.Dashboard, Group: Group, Visible: LoadDocsAsync, FormerHrefs: ["/api-docs"],
                Description: "The developer portal: the API's address, versions, authentication, reference and SDKs.");
            // the address of the reference UI comes from the API: this entry is made after Overview's visibility asked, and missing while it is unknown
            if (_docs is { } docs)
            {
                yield return new("Reference", docs.Url, Icons.Material.Outlined.MenuBook, ForceLoad: true, Group: Group, Order: 1, FormerHrefs: ["/swagger"],
                    Visible: services => Task.FromResult(_docs is not null && DeveloperPageOn(services)), Description: "The API reference: every endpoint, tried out in the page.");
            }

            yield return new("SDKs", "/developer#sdks", Icons.Material.Outlined.Inventory2, Group: Group, Order: 2, Visible: _ => Task.FromResult(_docs is { Portal: true }),
                Description: "Download generated API clients (SDKs) for your language.");
            yield return new("API keys", "/profile/api-keys", Icons.Material.Outlined.VpnKey, ApiKeyPermissions.Create, Group: Group, Order: 3,
                Description: "Your personal and publishable API keys: create, copy, revoke.");
            yield return new("Webhooks", "/admin/webhooks", Icons.Material.Outlined.Webhook, WebhookPermissions.Manage, Group: Group, Order: 4,
                Description: "Webhooks that notify other systems of changes.");
            yield return new("MCP", "/profile/api-keys#mcp", Icons.Material.Outlined.SmartToy, ApiKeyPermissions.Create, Group: Group, Order: 5,
                Description: "Connect AI clients such as Claude, VS Code or Cursor to the MCP server of the app.");
            yield return new("Web components", "/developer/web-components", Icons.Material.Outlined.Widgets, Group: Group, Order: 6, Visible: WidgetsAsync,
                Description: "Widgets of the app for other sites: browse, configure, preview and copy their HTML.");
        }
    }

    private async Task<bool> LoadDocsAsync(IServiceProvider services)
    {
        try
        {
            _docs = services.GetService<ICoworkeeApi>() is { } api && await api.GetApiDocsAsync() is { Url.Length: > 0 } docs ? docs : null;
        }
        catch (Exception exception) when (exception is ApiException or HttpRequestException or JsonException)
        {
            _docs = null;
        }

        // without the portal /developer answers "Not found."
        return _docs is { Portal: true };
    }

    // the reference UI is no page of the client: turning the developer page off does not drop it on its own
    private static bool DeveloperPageOn(IServiceProvider services) => services.GetService<CoworkeePages>()?.IsEnabled("developer") != false;

    private static async Task<bool> WidgetsAsync(IServiceProvider services)
    {
        try
        {
            return services.GetService<ICoworkeeApi>() is { } api && await api.GetWidgetsAsync() is not null;
        }
        catch (Exception exception) when (exception is ApiException or HttpRequestException or JsonException)
        {
            return false;
        }
    }
}
