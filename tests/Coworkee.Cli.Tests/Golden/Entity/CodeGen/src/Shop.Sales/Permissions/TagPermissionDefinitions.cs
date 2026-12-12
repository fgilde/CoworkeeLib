using Coworkee.Application.Authorization;
using Shop.Contracts.Sales;

namespace Shop.Sales.Permissions;

internal sealed class TagPermissionDefinitions : IPermissionDefinitionContributor
{
    public void Define(PermissionDefinitionContext context) =>
        context.Group(SalesPermissions.Tags.GroupName, "Sales: Tags")
            .Add(SalesPermissions.Tags.View, "View tags")
            .Add(SalesPermissions.Tags.Create, "Create tags", SalesPermissions.Tags.View)
            .Add(SalesPermissions.Tags.Edit, "Edit tags", SalesPermissions.Tags.View)
            .Add(SalesPermissions.Tags.Delete, "Delete tags", SalesPermissions.Tags.View);
}
