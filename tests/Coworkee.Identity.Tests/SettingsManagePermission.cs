using Coworkee.Application.Authorization;
using Coworkee.Contracts.Settings;

namespace Coworkee.Identity.Tests;

/// <summary>The settings module is not loaded here; the user field admin API asks for its permission.</summary>
public sealed class SettingsManagePermission : IPermissionDefinitionContributor
{
    public void Define(PermissionDefinitionContext context) => context.Group(SettingsPermissions.GroupName, "Settings").Add(SettingsPermissions.Manage, "Manage settings");
}
