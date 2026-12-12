using Coworkee.Client.Blazor;
using MudBlazor;
using Shop.Contracts.Sales;

namespace Shop.Web.Client.Navigation;

internal sealed class TagsNavigation : INavigationContributor
{
    public IEnumerable<CoworkeeNavItem> Items => [new("Tags", "/sales/tags", Icons.Material.Outlined.TableRows, SalesPermissions.Tags.View, Group: "Sales")];
}
