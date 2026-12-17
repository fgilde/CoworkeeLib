using MudBlazor;

namespace Coworkee.Client.Blazor.Pages.Admin;

/// <summary>An icon for a service by its name ("myapp-api", "mail", "pgadmin").</summary>
public static class ServiceIcons
{
    // the first part found wins: tools before the shorter parts they contain ("webdatastudio" before "web", "rediscommander-signin" before "redis")
    private static readonly (string Part, string Icon)[] Known =
    [
        ("webdatastudio", Icons.Material.Outlined.TableView),
        ("rediscommander", Icons.Material.Outlined.Terminal),
        ("redisinsight", Icons.Material.Outlined.Troubleshoot),
        ("rabbitmq", Icons.Material.Outlined.Hub),
        ("prometheus", Icons.Material.Outlined.QueryStats),
        ("grafana", Icons.Material.Outlined.Insights),
        ("signoz", Icons.Material.Outlined.Timeline),
        ("n8n", Icons.Material.Outlined.AccountTree),
        ("midway", Icons.Material.Outlined.SwapHoriz),
        ("uptimekuma", Icons.Material.Outlined.MonitorHeart),
        ("stirlingpdf", Icons.Material.Outlined.PictureAsPdf),
        // before "dashboard": OpenSearch Dashboards is a search tool
        ("opensearch", Icons.Material.Outlined.ManageSearch),
        ("meilisearch", Icons.Material.Outlined.ManageSearch),
        ("dashboard", Icons.Material.Outlined.Dashboard),
        ("jobs", Icons.Material.Outlined.Schedule),
        ("auth", Icons.Material.Outlined.Key),
        ("keycloak", Icons.Material.Outlined.Key),
        ("api", Icons.Material.Outlined.Api),
        ("web", Icons.Material.Outlined.Web),
        ("mail", Icons.Material.Outlined.Email),
        ("redis", Icons.Material.Outlined.Memory),
        ("pgadmin", Icons.Material.Outlined.Storage),
        ("postgres", Icons.Material.Outlined.Storage),
        ("elastic", Icons.Material.Outlined.ManageSearch),
        ("kibana", Icons.Material.Outlined.ManageSearch),
        ("worker", Icons.Material.Outlined.Engineering),
        ("antivirus", Icons.Material.Outlined.GppGood),
        ("clamav", Icons.Material.Outlined.GppGood),
    ];

    public static string For(string name) =>
        Known.FirstOrDefault(k => name.Contains(k.Part, StringComparison.OrdinalIgnoreCase)).Icon ?? Icons.Material.Outlined.Cloud;
}
