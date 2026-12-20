using Coworkee.Application.Authorization;
using Coworkee.Contracts.DynamicEntities;

namespace Coworkee.DynamicEntities;

internal sealed class DynamicEntitiesPermissionDefinitions : IPermissionDefinitionContributor
{
    public void Define(PermissionDefinitionContext context) =>
        context.Group(DynamicEntitiesPermissions.GroupName, "Dynamic data")
            .Add(DynamicEntitiesPermissions.Schemas.Manage, "Manage schemas")
            .Add(DynamicEntitiesPermissions.Mappings.Manage, "Manage mappings");
}
