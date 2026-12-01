using Coworkee.Contracts.Settings;

namespace Coworkee.Settings;

internal sealed class NavigationSettingDefinitions : ISettingDefinitionContributor
{
    public void Define(SettingDefinitionContext context) =>
        context.Group("Navigation", "Navigation", page: "/admin/navigation")
            .Add(NavigationSettings.Items, "Navigation", SettingType.Text, [SettingScope.Global], visibleToClient: true,
                description: "Sections and links of the navigation menu as JSON; links it does not name keep their default place.");
}
