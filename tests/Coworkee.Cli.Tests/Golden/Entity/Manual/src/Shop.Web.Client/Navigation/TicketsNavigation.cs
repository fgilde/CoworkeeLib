using Coworkee.Client.Blazor;
using MudBlazor;
using Shop.Contracts.Sales;

namespace Shop.Web.Client.Navigation;

internal sealed class TicketsNavigation : INavigationContributor
{
    public IEnumerable<CoworkeeNavItem> Items => [new("Tickets", "/sales/tickets", Icons.Material.Outlined.TableRows, SalesPermissions.Tickets.View, Group: "Sales")];
}
