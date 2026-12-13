namespace Coworkee.Contracts.Configuration;

public sealed class ExternalProviderOptions
{
    /// <summary>The scopes a provider asks for unless configured otherwise.</summary>
    public static IReadOnlyList<string> DefaultScopes { get; } = ["openid", "profile", "email"];

    /// <summary>The kind of provider; a provider configured without one is a generic OpenID Connect provider.</summary>
    public ExternalProviderType Type { get; set; }

    public string? DisplayName { get; set; }

    /// <summary>Issuer address, for Keycloak https://host/realms/{realm}.</summary>
    public string Authority { get; set; } = string.Empty;

    /// <summary>
    /// The address browsers sign in at when the auth server reaches the provider elsewhere (a container address as <see cref="Authority"/>,
    /// the reverse proxy's address here); the sign-in form may redirect there.
    /// </summary>
    public string? BrowserUrl { get; set; }

    public string ClientId { get; set; } = string.Empty;

    public string? ClientSecret { get; set; }

    public List<string> Scopes { get; set; } = [.. DefaultScopes];

    public bool RequireHttpsMetadata { get; set; } = true;

    /// <summary>Takes the provider's email addresses as verified even without an email_verified claim (a provider you run yourself).</summary>
    public bool TrustEmail { get; set; }

    /// <summary>Entra ID: the directory (tenant) id or domain.</summary>
    public string? TenantId { get; set; }

    /// <summary>Auth0: the tenant domain, e.g. example.eu.auth0.com.</summary>
    public string? Domain { get; set; }

    /// <summary>Apple: the Apple developer team id.</summary>
    public string? TeamId { get; set; }

    /// <summary>Apple: the id of the signing key.</summary>
    public string? KeyId { get; set; }

    /// <summary>Apple: the signing key (PEM) the client secret is made with.</summary>
    public string? PrivateKey { get; set; }

    /// <summary>A disabled provider stays configured but is not offered.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Position among the providers on the sign-in page; empty sorts last.</summary>
    public int? Order { get; set; }

    /// <summary>Text of the sign-in button; empty is the <see cref="DisplayName"/>.</summary>
    public string? ButtonLabel { get; set; }

    /// <summary>Icon of the sign-in button; empty is the brand's icon.</summary>
    public string? IconUrl { get; set; }

    /// <summary>A copy without <see cref="ClientSecret"/> and <see cref="PrivateKey"/>, safe to show.</summary>
    public ExternalProviderOptions WithoutSecrets()
    {
        var copy = (ExternalProviderOptions)MemberwiseClone();
        copy.Scopes = [.. Scopes];
        copy.ClientSecret = null;
        copy.PrivateKey = null;
        return copy;
    }
}
