using Coworkee.Client.Blazor;
using MudBlazor;
using Shop.Contracts.Sales;

namespace Shop.Web.Client.Navigation;

internal sealed class OrdersNavigation : INavigationContributor
{
    public IEnumerable<CoworkeeNavItem> Items => [new("Orders", "/sales/orders", Icons.Material.Outlined.TableRows, SalesPermissions.Orders.View, Group: "Sales")];
}
