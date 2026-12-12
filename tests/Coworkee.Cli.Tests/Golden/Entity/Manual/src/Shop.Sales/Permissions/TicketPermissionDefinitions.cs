using Coworkee.Application.Authorization;
using Shop.Contracts.Sales;

namespace Shop.Sales.Permissions;

internal sealed class TicketPermissionDefinitions : IPermissionDefinitionContributor
{
    public void Define(PermissionDefinitionContext context) =>
        context.Group(SalesPermissions.Tickets.GroupName, "Sales: Tickets")
            .Add(SalesPermissions.Tickets.View, "View tickets")
            .Add(SalesPermissions.Tickets.Create, "Create tickets", SalesPermissions.Tickets.View)
            .Add(SalesPermissions.Tickets.Edit, "Edit tickets", SalesPermissions.Tickets.View)
            .Add(SalesPermissions.Tickets.Delete, "Delete tickets", SalesPermissions.Tickets.View);
}
