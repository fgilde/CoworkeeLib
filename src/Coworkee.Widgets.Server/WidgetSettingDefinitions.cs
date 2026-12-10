using Coworkee.Contracts.Net;
using Coworkee.Contracts.Settings;
using Coworkee.Contracts.Widgets;
using Coworkee.Settings;

namespace Coworkee.Widgets.Server;

internal sealed class WidgetSettingDefinitions : ISettingDefinitionContributor
{
    public void Define(SettingDefinitionContext context)
    {
        SettingScope[] global = [SettingScope.Global];
        context.Group(WidgetSettingNames.Group, "Web components", page: "/developer/web-components")
            .Add(WidgetSettingNames.Origins, "Web component origins", SettingType.Text, global,
                description: "Sites whose pages may embed the web components and sign in, one per line, like https://shop.example.com. The sites of publishable keys and the app's own pages need no entry.",
                check: OriginsProblem)
            .Add(WidgetSettingNames.OnlyListedOrigins, "Only listed origins", SettingType.Bool, global, "false",
                description: "Anonymous web components work only on the listed sites, the sites of publishable keys and the app's own pages. Off, any site may show them.")
            .Add(WidgetSettingNames.AllowedIpRanges, "Allowed IP ranges", SettingType.Text, global,
                description: "Anonymous web components answer only visitors from these networks, one range per line, like 203.0.113.0/24. Empty allows any address.",
                check: v => { try { IpRange.ParseList(v); return null; } catch (FormatException e) { return e.Message; } });
    }

    private static string? OriginsProblem(string value) =>
        WidgetOrigins.Lines(value).FirstOrDefault(line => WidgetOrigin.Normalize(line) is null) is { } bad ? $"'{bad}' is no site address like https://shop.example.com." : null;
}
