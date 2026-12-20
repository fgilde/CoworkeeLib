using Coworkee.Client.Blazor.Navigation;
using Coworkee.Contracts.DynamicEntities;

namespace Coworkee.Client.Blazor.DynamicEntities.Navigation;

/// <summary>The schemas, value lists, constants and mappings among the administration pages; one set of schemas per installation, so only the system tenant has the entry.</summary>
internal sealed class DynamicAdminNavigation : INavigationContributor
{
    public IEnumerable<CoworkeeNavItem> Items =>
    [
        new("Schemas", "/admin/schemas", MudBlazor.Icons.Material.Outlined.Schema, DynamicEntitiesPermissions.Schemas.Manage, Group: NavigationGroups.System, Order: 6, HostOnly: true,
            Description: "Entities defined here instead of in code: their properties and groups, in versions that are published."),
        new("Value lists", "/admin/value-lists", MudBlazor.Icons.Material.Outlined.FormatListBulleted, DynamicEntitiesPermissions.Schemas.Manage, Group: NavigationGroups.System,
            Order: 7, HostOnly: true, Description: "The values properties choose from, with attributes per period, and the constants formulas read."),
        new("Mappings", "/admin/mappings", MudBlazor.Icons.Material.Outlined.CompareArrows, DynamicEntitiesPermissions.Mappings.Manage, Group: NavigationGroups.System,
            Order: 8, HostOnly: true, Description: "How records of one set become records of another: a formula per field, to transfer records or view them as the other set."),
    ];
}
