namespace Coworkee.Client.Blazor.Navigation;

public static class NavigationGroups
{
    public const string Administration = "Administration";

    /// <summary>The developer area: docs, SDKs, API keys, webhooks, MCP and web components.</summary>
    public const string Api = "API";

    public const string Identity = Administration + "/Identity";

    public const string System = Administration + "/System";

    public const string UserInterface = Administration + "/User interface";

    public const string Communication = Administration + "/Communication";

    public const string Localization = Administration + "/Localization";

    public const string Monitoring = Administration + "/Monitoring";
}
