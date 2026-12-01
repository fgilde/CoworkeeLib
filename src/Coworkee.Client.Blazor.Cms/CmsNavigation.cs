using Coworkee.Contracts.Cms;

namespace Coworkee.Client.Blazor.Cms;

internal sealed class CmsNavigation : INavigationContributor
{
    public IEnumerable<CoworkeeNavItem> Items =>
    [
        new("Pages", "/admin/pages", MudBlazor.Icons.Material.Outlined.Article, CmsPermissions.Manage, Group: Navigation.NavigationGroups.UserInterface, Order: 4,
            Description: "Pages in Markdown or HTML with versions and access rules, e.g. imprint or help; shown in the navigation, the header or the footer."),
    ];
}
