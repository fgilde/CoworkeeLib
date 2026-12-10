namespace Coworkee.Contracts.Widgets;

/// <summary>The global settings of the web components: which sites may embed them and from where anonymous widgets answer.</summary>
public static class WidgetSettingNames
{
    public const string Group = "Widgets";

    /// <summary>Sites whose pages may embed the widgets and sign in, one origin per line.</summary>
    public const string Origins = "Widgets.Origins";

    /// <summary>"true": anonymous widgets work only on the listed sites, the sites of publishable keys and the app's own pages.</summary>
    public const string OnlyListedOrigins = "Widgets.OnlyListedOrigins";

    /// <summary>Networks anonymous widgets answer, one CIDR range per line; empty: any address.</summary>
    public const string AllowedIpRanges = "Widgets.AllowedIpRanges";
}
