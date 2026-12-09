namespace Coworkee.Widgets.Server;

/// <summary>Where the widgets are served. Section <see cref="Section"/>.</summary>
public sealed class WidgetServerOptions
{
    public const string Section = "Coworkee:Widgets";

    /// <summary>The API's public address (behind a proxy or the BFF); null: the address of each request.</summary>
    public string? PublicUrl { get; set; }

    /// <summary>The auth server client the widgets sign in with.</summary>
    public string ClientId { get; set; } = "widgets";

    /// <summary>The app's name on the sign-in and consent pages; null: the auth server's display name.</summary>
    public string? AppName { get; set; }

    /// <summary>The path of the widgets app, its <c>StaticWebAssetBasePath</c>; the loader, manifest and preview frame live here too.</summary>
    public string BasePath { get; set; } = "/widgets";

    /// <summary>The web app's public origins: its pages (CMS pages, the preview frame) count as the app's own.</summary>
    public List<string> AppOrigins { get; set; } = [];
}
