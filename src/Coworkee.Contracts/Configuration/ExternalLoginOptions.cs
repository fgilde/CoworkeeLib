namespace Coworkee.Contracts.Configuration;

public sealed class ExternalLoginOptions
{
    public LoginMode Mode { get; set; } = LoginMode.Both;

    /// <summary>Operator escape hatch (e.g. <c>Coworkee__Auth__External__ModeOverride=Both</c>): when set it wins over the stored setting, so a failing provider never locks everybody out.</summary>
    public LoginMode? ModeOverride { get; set; }

    /// <summary>Creates a user on the first external sign-in when no user has the email yet and registration allows the address.</summary>
    public bool AutoProvision { get; set; } = true;

    /// <summary>OpenID Connect providers by scheme name, e.g. "keycloak".</summary>
    public Dictionary<string, ExternalProviderOptions> Providers { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public ExternalLoginOptions AddOpenIdConnect(string scheme, string authority, string clientId, string? clientSecret, Action<ExternalProviderOptions>? configure = null) =>
        Add(scheme, ExternalProviderType.OpenIdConnect, p => (p.Authority, p.ClientId, p.ClientSecret) = (authority, clientId, clientSecret), configure);

    public ExternalLoginOptions AddKeycloak(string scheme, string authority, string clientId, string? clientSecret, Action<ExternalProviderOptions>? configure = null) =>
        Add(scheme, ExternalProviderType.Keycloak, p => (p.Authority, p.ClientId, p.ClientSecret) = (authority, clientId, clientSecret), configure);

    public ExternalLoginOptions AddGoogle(string clientId, string clientSecret, string scheme = "google", Action<ExternalProviderOptions>? configure = null) =>
        AddClient(scheme, ExternalProviderType.Google, clientId, clientSecret, configure);

    public ExternalLoginOptions AddMicrosoft(string clientId, string clientSecret, string scheme = "microsoft", Action<ExternalProviderOptions>? configure = null) =>
        AddClient(scheme, ExternalProviderType.Microsoft, clientId, clientSecret, configure);

    public ExternalLoginOptions AddEntraId(string scheme, string tenantId, string clientId, string clientSecret, Action<ExternalProviderOptions>? configure = null) =>
        Add(scheme, ExternalProviderType.EntraId, p => (p.TenantId, p.ClientId, p.ClientSecret) = (tenantId, clientId, clientSecret), configure);

    public ExternalLoginOptions AddLinkedIn(string clientId, string clientSecret, string scheme = "linkedin", Action<ExternalProviderOptions>? configure = null) =>
        AddClient(scheme, ExternalProviderType.LinkedIn, clientId, clientSecret, configure);

    public ExternalLoginOptions AddAuth0(string domain, string clientId, string clientSecret, string scheme = "auth0", Action<ExternalProviderOptions>? configure = null) =>
        Add(scheme, ExternalProviderType.Auth0, p => (p.Domain, p.ClientId, p.ClientSecret) = (domain, clientId, clientSecret), configure);

    public ExternalLoginOptions AddApple(string clientId, string teamId, string keyId, string privateKey, string scheme = "apple", Action<ExternalProviderOptions>? configure = null) =>
        Add(scheme, ExternalProviderType.Apple, p => (p.ClientId, p.TeamId, p.KeyId, p.PrivateKey) = (clientId, teamId, keyId, privateKey), configure);

    public ExternalLoginOptions AddGitHub(string clientId, string clientSecret, string scheme = "github", Action<ExternalProviderOptions>? configure = null) =>
        AddClient(scheme, ExternalProviderType.GitHub, clientId, clientSecret, configure);

    public ExternalLoginOptions AddSpotify(string clientId, string clientSecret, string scheme = "spotify", Action<ExternalProviderOptions>? configure = null) =>
        AddClient(scheme, ExternalProviderType.Spotify, clientId, clientSecret, configure);

    public ExternalLoginOptions AddDiscord(string clientId, string clientSecret, string scheme = "discord", Action<ExternalProviderOptions>? configure = null) =>
        AddClient(scheme, ExternalProviderType.Discord, clientId, clientSecret, configure);

    private ExternalLoginOptions AddClient(string scheme, ExternalProviderType type, string clientId, string clientSecret, Action<ExternalProviderOptions>? configure) =>
        Add(scheme, type, p => (p.ClientId, p.ClientSecret) = (clientId, clientSecret), configure);

    private ExternalLoginOptions Add(string scheme, ExternalProviderType type, Action<ExternalProviderOptions> set, Action<ExternalProviderOptions>? configure)
    {
        var provider = new ExternalProviderOptions { Type = type, DisplayName = ExternalProviderBrands.For(type).Name };
        set(provider);
        configure?.Invoke(provider);
        Providers[scheme] = provider;
        return this;
    }
}
