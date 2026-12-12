using Coworkee.Application.Authorization;
using Shop.Contracts.Sales;

namespace Shop.Sales.Permissions;

internal sealed class LinePermissionDefinitions : IPermissionDefinitionContributor
{
    public void Define(PermissionDefinitionContext context) =>
        context.Group(SalesPermissions.Lines.GroupName, "Sales: Lines")
            .Add(SalesPermissions.Lines.View, "View lines", SalesPermissions.Orders.View)
            .Add(SalesPermissions.Lines.Create, "Create lines", SalesPermissions.Lines.View)
            .Add(SalesPermissions.Lines.Edit, "Edit lines", SalesPermissions.Lines.View)
            .Add(SalesPermissions.Lines.Delete, "Delete lines", SalesPermissions.Lines.View);
}
