using Coworkee.Application.Authorization;
using Shop.Contracts.Sales;

namespace Shop.Sales.Permissions;

internal sealed class OrderPermissionDefinitions : IPermissionDefinitionContributor
{
    public void Define(PermissionDefinitionContext context) =>
        context.Group(SalesPermissions.Orders.GroupName, "Sales: Orders")
            .Add(SalesPermissions.Orders.View, "View orders")
            .Add(SalesPermissions.Orders.Create, "Create orders", SalesPermissions.Orders.View)
            .Add(SalesPermissions.Orders.Edit, "Edit orders", SalesPermissions.Orders.View)
            .Add(SalesPermissions.Orders.Delete, "Delete orders", SalesPermissions.Orders.View);
}
