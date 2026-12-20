using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.ExternalApis.Api;
using Coworkee.Client.Blazor.ExternalApis.Components;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Contracts.ExternalApis;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Client.Blazor.ExternalApis;

public static class ExternalApisClientExtensions
{
    /// <summary>
    /// External APIs: the page /admin/external-apis (key external-apis; jobs for who may send, connections, operations and bindings for who
    /// manages them), the send action in the toolbar of every OData list (on the selected rows) and of record pages (<see cref="RecordToolbarItems"/>),
    /// shown only where a binding exists and the user may send.
    /// </summary>
    public static IServiceCollection AddCoworkeeExternalApis(this IServiceCollection services, Uri baseAddress)
    {
        services.AddHttpClient<IExternalApisApi, ExternalApisApi>(client => client.BaseAddress = baseAddress);
        services.AddSingleton(new CoworkeePage("external-apis", typeof(Pages.ExternalApis), "admin/external-apis"));
        services.AddSingleton<INavigationContributor, ExternalApisNavigation>();
        services.AddSingleton(new DataTableToolbarItem(typeof(ListSendAction)));
        services.AddSingleton(new RecordToolbarItem(typeof(RecordSendAction)));
        return services;
    }
}

internal sealed class ExternalApisNavigation : INavigationContributor
{
    public IEnumerable<CoworkeeNavItem> Items =>
    [
        new("External APIs", "/admin/external-apis", MudBlazor.Icons.Material.Outlined.CloudSync, ExternalApiPermissions.Send, Group: NavigationGroups.System, Order: 9,
            Description: "Outside systems records are sent to: connections, operations, bindings to sets, and the jobs of the calls."),
    ];
}
