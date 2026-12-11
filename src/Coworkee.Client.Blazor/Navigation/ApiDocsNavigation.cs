using System.Text.Json;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts.Ai;
using Coworkee.Contracts.ApiDocs;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Settings;
using Coworkee.Contracts.Webhooks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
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

    public IEnumerable<CoworkeeNavItem> Items =>
    [
        // a saved arrangement or a Hide of the former single entry /api-docs applies to Overview
        new("Overview", "/developer", Icons.Material.Outlined.Dashboard, Group: Group, Visible: PortalAsync, FormerHrefs: ["/api-docs"],
            Description: "The developer portal: the API's address, versions, authentication, reference and SDKs."),
        // the API redirects /api-docs?reference to its default reference UI; arrangements saved under a reference UI's own address still apply.
        // A page of its own with its own navigation: a new tab by default
        new("Reference", "/api-docs?reference", Icons.Material.Outlined.MenuBook, ForceLoad: true, Group: Group, Order: 1, Visible: ReferenceAsync,
            FormerHrefs: ["/swagger", "/scalar", "/redoc"], Description: "The API reference: every endpoint, tried out in the page.", OpenMode: NavOpenMode.Standalone),
        new("SDKs", "/developer#sdks", Icons.Material.Outlined.Inventory2, Group: Group, Order: 2, Visible: PortalAsync,
            Description: "Download generated API clients (SDKs) for your language."),
        new("API keys", "/profile/api-keys", Icons.Material.Outlined.VpnKey, ApiKeyPermissions.Create, Group: Group, Order: 3,
            Description: "Your personal and publishable API keys: create, copy, revoke."),
        new("Webhooks", "/admin/webhooks", Icons.Material.Outlined.Webhook, WebhookPermissions.Manage, Group: Group, Order: 4,
            Description: "Webhooks that notify other systems of changes."),
        // an MCP client's key needs the assistant permission
        new("MCP", "/profile/api-keys#mcp", Icons.Material.Outlined.SmartToy, ApiKeyPermissions.Create, Group: Group, Order: 5,
            Visible: services => GrantedAsync(services, AiPermissions.Chat),
            Description: "Connect AI clients such as Claude, VS Code or Cursor to the MCP server of the app."),
        new("Web components", "/developer/web-components", Icons.Material.Outlined.Widgets, Group: Group, Order: 6, Visible: WidgetsAsync,
            Description: "Web components of the app for other sites: browse, configure, preview and copy their HTML."),
    ];

    // without the portal /developer answers "Not found."
    private static async Task<bool> PortalAsync(IServiceProvider services) => await DocsAsync(services) is { Portal: true };

    // the reference UI is no page of the client: turning the developer page off does not drop it on its own
    private static async Task<bool> ReferenceAsync(IServiceProvider services) =>
        services.GetService<CoworkeePages>()?.IsEnabled("developer") != false && await DocsAsync(services) is not null;

    private static async Task<ApiDocsDto?> DocsAsync(IServiceProvider services)
    {
        try
        {
            return services.GetService<ApiDocsStore>() is { } docs ? await docs.GetAsync() : null;
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException)
        {
            return null;
        }
    }

    private static async Task<bool> GrantedAsync(IServiceProvider services, string permission) =>
        services.GetService<AuthenticationStateProvider>() is { } authentication && services.GetService<IAuthorizationService>() is { } authorization
        && (await authorization.AuthorizeAsync((await authentication.GetAuthenticationStateAsync()).User, PermissionPolicy.For(permission))).Succeeded;

    private static async Task<bool> WidgetsAsync(IServiceProvider services)
    {
        try
        {
            return services.GetService<WidgetsInfoStore>() is { } widgets && await widgets.AvailableAsync();
        }
        catch (Exception exception) when (exception is ApiException or HttpRequestException or JsonException)
        {
            return false;
        }
    }
}
