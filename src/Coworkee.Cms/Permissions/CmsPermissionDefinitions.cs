using Coworkee.Application.Authorization;
using Coworkee.Contracts.Cms;

namespace Coworkee.Cms.Permissions;

internal sealed class CmsPermissionDefinitions : IPermissionDefinitionContributor
{
    public void Define(PermissionDefinitionContext context) =>
        context.Group(CmsPermissions.GroupName, "Pages")
            .Add(CmsPermissions.Manage, "Create, edit and delete pages");
}
