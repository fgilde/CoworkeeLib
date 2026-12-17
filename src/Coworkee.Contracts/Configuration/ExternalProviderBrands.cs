namespace Coworkee.Contracts.Configuration;

/// <summary>A field of a provider's configuration; <see cref="Name"/> is the <see cref="ExternalProviderOptions"/> property.</summary>
public sealed record ExternalProviderField(string Name, bool Required, bool Secret);

public static class ExternalProviderFields
{
    public const string Authority = nameof(ExternalProviderOptions.Authority);
    public const string ClientId = nameof(ExternalProviderOptions.ClientId);
    public const string ClientSecret = nameof(ExternalProviderOptions.ClientSecret);
    public const string TenantId = nameof(ExternalProviderOptions.TenantId);
    public const string Domain = nameof(ExternalProviderOptions.Domain);
    public const string TeamId = nameof(ExternalProviderOptions.TeamId);
    public const string KeyId = nameof(ExternalProviderOptions.KeyId);
    public const string PrivateKey = nameof(ExternalProviderOptions.PrivateKey);
    public const string Scopes = nameof(ExternalProviderOptions.Scopes);
    public const string TrustEmail = nameof(ExternalProviderOptions.TrustEmail);
}

/// <summary>What is known about a kind of provider: its look, where to register an app and which fields it needs.</summary>
public sealed record ExternalProviderBrand(
    ExternalProviderType Type,
    string Name,
    string Color,
    string IconPath,
    string HowToUrl,
    IReadOnlyList<ExternalProviderField> Fields,
    bool NeedsOAuthPackage)
{
    /// <summary>The icon as SVG content for a 24x24 viewBox.</summary>
    public string IconSvg => $"<path d=\"{IconPath}\"/>";
}

/// <summary>
/// The providers' brands. Icon paths (24x24) are compiled in, nothing is loaded from a CDN. Sources: Google, Apple, GitHub, Spotify, Discord, Auth0 and Keycloak
/// from the simple-icons npm package 16.41.0 (CC0), LinkedIn from simple-icons 13.0.0 (the last version that has it; it is LinkedIn's "in" mark),
/// Microsoft and Entra ID the four-squares mark, the generic key icon from Material Design Icons "vpn_key" (Apache 2.0).
/// The marks belong to their owners and are used only to name the provider on its sign-in button.
/// </summary>
public static class ExternalProviderBrands
{
    /// <summary>The icon of a provider without a brand mark (a key).</summary>
    public const string GenericIconPath = "M12.65 10C11.83 7.67 9.61 6 7 6c-3.31 0-6 2.69-6 6s2.69 6 6 6c2.61 0 4.83-1.67 5.65-4H17v4h4v-4h2v-4H12.65zM7 14c-1.1 0-2-.9-2-2s.9-2 2-2 2 .9 2 2-.9 2-2 2z";

    private const string Squares = "M0 0h11.4v11.4H0zM12.6 0H24v11.4H12.6zM0 12.6h11.4V24H0zM12.6 12.6H24V24H12.6z";

    private static ExternalProviderField Req(string name, bool secret = false) => new(name, true, secret);

    private static ExternalProviderField Opt(string name, bool secret = false) => new(name, false, secret);

    private static readonly ExternalProviderField TrustEmail = Opt(ExternalProviderFields.TrustEmail);

    private static ExternalProviderField[] Client(params ExternalProviderField[] first) =>
        [.. first, Req(ExternalProviderFields.ClientId), Req(ExternalProviderFields.ClientSecret, true), TrustEmail];

    private static ExternalProviderField[] Generic() =>
        [Req(ExternalProviderFields.Authority), Req(ExternalProviderFields.ClientId), Opt(ExternalProviderFields.ClientSecret, true), Opt(ExternalProviderFields.Scopes), TrustEmail];

    public static IReadOnlyList<ExternalProviderBrand> All { get; } =
    [
        new(ExternalProviderType.OpenIdConnect, "OpenID Connect", "currentColor", GenericIconPath, "https://openid.net/developers/how-connect-works/", Generic(), false),
        new(ExternalProviderType.Keycloak, "Keycloak", "#4D4D4D",
            "m18.742 1.182-12.493.002C4.155 4.784 2.079 8.393 0 12.002c2.071 3.612 4.162 7.214 6.252 10.816l12.49-.004 3.089-5.404h2.158v-.002H24L23.996 6.59h-2.168zM8.327 4.792h2.081l1.04 1.8-3.12 5.413 3.117 5.403-1.035 1.81H8.327a2047.566 2047.566 0 0 0-4.168-7.204C5.547 9.606 6.937 7.2 8.327 4.792Zm6.241 0 2.086.003c1.393 2.405 2.78 4.813 4.166 7.222l-4.167 7.2h-2.08c-.382-.562-1.038-1.808-1.038-1.808l3.123-5.405-3.124-5.413z",
            "https://www.keycloak.org/docs/latest/server_admin/#_oidc_clients", Generic(), false),
        new(ExternalProviderType.Microsoft, "Microsoft", "#5E5E5E", Squares, "https://learn.microsoft.com/entra/identity-platform/quickstart-register-app", Client(), false),
        new(ExternalProviderType.EntraId, "Entra ID", "#0078D4", Squares, "https://learn.microsoft.com/entra/identity-platform/quickstart-register-app", Client(Req(ExternalProviderFields.TenantId)), false),
        new(ExternalProviderType.Google, "Google", "#4285F4",
            "M12.48 10.92v3.28h7.84c-.24 1.84-.853 3.187-1.787 4.133-1.147 1.147-2.933 2.4-6.053 2.4-4.827 0-8.6-3.893-8.6-8.72s3.773-8.72 8.6-8.72c2.6 0 4.507 1.027 5.907 2.347l2.307-2.307C18.747 1.44 16.133 0 12.48 0 5.867 0 .307 5.387.307 12s5.56 12 12.173 12c3.573 0 6.267-1.173 8.373-3.36 2.16-2.16 2.84-5.213 2.84-7.667 0-.76-.053-1.467-.173-2.053H12.48z",
            "https://developers.google.com/identity/protocols/oauth2/openid-connect#appsetup", Client(), false),
        new(ExternalProviderType.Apple, "Apple", "#000000",
            "M12.152 6.896c-.948 0-2.415-1.078-3.96-1.04-2.04.027-3.91 1.183-4.961 3.014-2.117 3.675-.546 9.103 1.519 12.09 1.013 1.454 2.208 3.09 3.792 3.039 1.52-.065 2.09-.987 3.935-.987 1.831 0 2.35.987 3.96.948 1.637-.026 2.676-1.48 3.676-2.948 1.156-1.688 1.636-3.325 1.662-3.415-.039-.013-3.182-1.221-3.22-4.857-.026-3.04 2.48-4.494 2.597-4.559-1.429-2.09-3.623-2.324-4.39-2.376-2-.156-3.675 1.09-4.61 1.09zM15.53 3.83c.843-1.012 1.4-2.427 1.245-3.83-1.207.052-2.662.805-3.532 1.818-.78.896-1.454 2.338-1.273 3.714 1.338.104 2.715-.688 3.559-1.701",
            "https://developer.apple.com/help/account/configure-app-capabilities/configure-sign-in-with-apple-for-the-web",
            [Req(ExternalProviderFields.ClientId), Req(ExternalProviderFields.TeamId), Req(ExternalProviderFields.KeyId), Req(ExternalProviderFields.PrivateKey, true), TrustEmail], true),
        new(ExternalProviderType.LinkedIn, "LinkedIn", "#0A66C2",
            "M20.447 20.452h-3.554v-5.569c0-1.328-.027-3.037-1.852-3.037-1.853 0-2.136 1.445-2.136 2.939v5.667H9.351V9h3.414v1.561h.046c.477-.9 1.637-1.85 3.37-1.85 3.601 0 4.267 2.37 4.267 5.455v6.286zM5.337 7.433c-1.144 0-2.063-.926-2.063-2.065 0-1.138.92-2.063 2.063-2.063 1.14 0 2.064.925 2.064 2.063 0 1.139-.925 2.065-2.064 2.065zm1.782 13.019H3.555V9h3.564v11.452zM22.225 0H1.771C.792 0 0 .774 0 1.729v20.542C0 23.227.792 24 1.771 24h20.451C23.2 24 24 23.227 24 22.271V1.729C24 .774 23.2 0 22.222 0h.003z",
            "https://learn.microsoft.com/linkedin/consumer/integrations/self-serve/sign-in-with-linkedin-v2", Client(), false),
        new(ExternalProviderType.Auth0, "Auth0", "#EB5424",
            "M21.98 7.448L19.62 0H4.347L2.02 7.448c-1.352 4.312.03 9.206 3.815 12.015L12.007 24l6.157-4.552c3.755-2.81 5.182-7.688 3.815-12.015l-6.16 4.58 2.343 7.45-6.157-4.597-6.158 4.58 2.358-7.433-6.188-4.55 7.63-.045L12.008 0l2.356 7.404 7.615.044z",
            "https://auth0.com/docs/get-started/applications/application-settings", Client(Req(ExternalProviderFields.Domain)), false),
        new(ExternalProviderType.GitHub, "GitHub", "#181717",
            "M12 .297c-6.63 0-12 5.373-12 12 0 5.303 3.438 9.8 8.205 11.385.6.113.82-.258.82-.577 0-.285-.01-1.04-.015-2.04-3.338.724-4.042-1.61-4.042-1.61C4.422 18.07 3.633 17.7 3.633 17.7c-1.087-.744.084-.729.084-.729 1.205.084 1.838 1.236 1.838 1.236 1.07 1.835 2.809 1.305 3.495.998.108-.776.417-1.305.76-1.605-2.665-.3-5.466-1.332-5.466-5.93 0-1.31.465-2.38 1.235-3.22-.135-.303-.54-1.523.105-3.176 0 0 1.005-.322 3.3 1.23.96-.267 1.98-.399 3-.405 1.02.006 2.04.138 3 .405 2.28-1.552 3.285-1.23 3.285-1.23.645 1.653.24 2.873.12 3.176.765.84 1.23 1.91 1.23 3.22 0 4.61-2.805 5.625-5.475 5.92.42.36.81 1.096.81 2.22 0 1.606-.015 2.896-.015 3.286 0 .315.21.69.825.57C20.565 22.092 24 17.592 24 12.297c0-6.627-5.373-12-12-12",
            "https://docs.github.com/apps/oauth-apps/building-oauth-apps/creating-an-oauth-app", Client(), true),
        new(ExternalProviderType.Spotify, "Spotify", "#1ED760",
            "M12 0C5.4 0 0 5.4 0 12s5.4 12 12 12 12-5.4 12-12S18.66 0 12 0zm5.521 17.34c-.24.359-.66.48-1.021.24-2.82-1.74-6.36-2.101-10.561-1.141-.418.122-.779-.179-.899-.539-.12-.421.18-.78.54-.9 4.56-1.021 8.52-.6 11.64 1.32.42.18.479.659.301 1.02zm1.44-3.3c-.301.42-.841.6-1.262.3-3.239-1.98-8.159-2.58-11.939-1.38-.479.12-1.02-.12-1.14-.6-.12-.48.12-1.021.6-1.141C9.6 9.9 15 10.561 18.72 12.84c.361.181.54.78.241 1.2zm.12-3.36C15.24 8.4 8.82 8.16 5.16 9.301c-.6.179-1.2-.181-1.38-.721-.18-.601.18-1.2.72-1.381 4.26-1.26 11.28-1.02 15.721 1.621.539.3.719 1.02.419 1.56-.299.421-1.02.599-1.559.3z",
            "https://developer.spotify.com/documentation/web-api/concepts/apps", Client(), true),
        new(ExternalProviderType.Discord, "Discord", "#5865F2",
            "M20.317 4.3698a19.7913 19.7913 0 00-4.8851-1.5152.0741.0741 0 00-.0785.0371c-.211.3753-.4447.8648-.6083 1.2495-1.8447-.2762-3.68-.2762-5.4868 0-.1636-.3933-.4058-.8742-.6177-1.2495a.077.077 0 00-.0785-.037 19.7363 19.7363 0 00-4.8852 1.515.0699.0699 0 00-.0321.0277C.5334 9.0458-.319 13.5799.0992 18.0578a.0824.0824 0 00.0312.0561c2.0528 1.5076 4.0413 2.4228 5.9929 3.0294a.0777.0777 0 00.0842-.0276c.4616-.6304.8731-1.2952 1.226-1.9942a.076.076 0 00-.0416-.1057c-.6528-.2476-1.2743-.5495-1.8722-.8923a.077.077 0 01-.0076-.1277c.1258-.0943.2517-.1923.3718-.2914a.0743.0743 0 01.0776-.0105c3.9278 1.7933 8.18 1.7933 12.0614 0a.0739.0739 0 01.0785.0095c.1202.099.246.1981.3728.2924a.077.077 0 01-.0066.1276 12.2986 12.2986 0 01-1.873.8914.0766.0766 0 00-.0407.1067c.3604.698.7719 1.3628 1.225 1.9932a.076.076 0 00.0842.0286c1.961-.6067 3.9495-1.5219 6.0023-3.0294a.077.077 0 00.0313-.0552c.5004-5.177-.8382-9.6739-3.5485-13.6604a.061.061 0 00-.0312-.0286zM8.02 15.3312c-1.1825 0-2.1569-1.0857-2.1569-2.419 0-1.3332.9555-2.4189 2.157-2.4189 1.2108 0 2.1757 1.0952 2.1568 2.419 0 1.3332-.9555 2.4189-2.1569 2.4189zm7.9748 0c-1.1825 0-2.1569-1.0857-2.1569-2.419 0-1.3332.9554-2.4189 2.1569-2.4189 1.2108 0 2.1757 1.0952 2.1568 2.419 0 1.3332-.946 2.4189-2.1568 2.4189Z",
            "https://discord.com/developers/docs/topics/oauth2", Client(), true),
    ];

    public static ExternalProviderBrand For(ExternalProviderType type) => All.First(b => b.Type == type);
}
