using Coworkee.Client.Blazor;
using MudBlazor;
using Shop.Contracts.Sales;

namespace Shop.Web.Client.Navigation;

internal sealed class LinesNavigation : INavigationContributor
{
    public IEnumerable<CoworkeeNavItem> Items => [new("Lines", "/sales/lines", Icons.Material.Outlined.TableRows, SalesPermissions.Lines.View, Group: "Sales")];
}
