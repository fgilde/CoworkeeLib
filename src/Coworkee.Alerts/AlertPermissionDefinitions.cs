using Coworkee.Application.Authorization;
using Coworkee.Contracts.Alerts;

namespace Coworkee.Alerts;

internal sealed class AlertPermissionDefinitions : IPermissionDefinitionContributor
{
    public void Define(PermissionDefinitionContext context) =>
        context.Group(AlertPermissions.GroupName, "Alerts")
            .Add(AlertPermissions.View, "See alerts and acknowledge them")
            .Add(AlertPermissions.Manage, "Manage alert rules", AlertPermissions.View);
}
