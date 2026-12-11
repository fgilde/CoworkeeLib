namespace Coworkee.Contracts.Settings;

/// <summary>How an entry of the navigation opens.</summary>
public enum NavOpenMode
{
    /// <summary>As its target suggests: pages of the app in the layout, external links in a new tab, a page of the content management as its own layout setting says.</summary>
    Default,

    /// <summary>Inside the app's layout; a server page or an external site shows in a frame there.</summary>
    InLayout,

    /// <summary>In a new tab, a page of the app without its layout.</summary>
    Standalone,
}
