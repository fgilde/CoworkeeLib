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

    /// <summary>The rate limits of the anonymous widget endpoints, section <c>Coworkee:Widgets:Anonymous</c>.</summary>
    public WidgetAnonymousOptions Anonymous { get; set; } = new();
}

/// <summary>
/// The permit limits per minute of the anonymous widget endpoints (<see cref="WidgetEndpointExtensions.AllowWidgetAnonymous{TBuilder}"/>): they become the
/// built-in rules of the rate limit policies <c>widgets</c> and <c>widgetsOrigin</c>. What wins, first to last: rules stored by administrators,
/// <c>Coworkee:RateLimiting:Policies:widgets</c> / <c>widgetsOrigin</c>, these values, the library's defaults.
/// </summary>
public sealed class WidgetAnonymousOptions
{
    /// <summary>Calls per minute of one visitor (client IP address, behind trusted proxies the forwarded one).</summary>
    public int PermitLimit { get; set; } = 60;

    /// <summary>Calls per minute from the pages of one site (origin); the app's own pages count per visitor.</summary>
    public int OriginPermitLimit { get; set; } = 600;
}
