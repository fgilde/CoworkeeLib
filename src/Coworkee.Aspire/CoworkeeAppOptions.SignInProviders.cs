using Coworkee.Contracts.Configuration;

namespace Aspire.Hosting;

/// <summary>A sign-in provider the app host wires at the auth server; its credentials are parameters named after the <see cref="Scheme"/>.</summary>
public sealed class CoworkeeSignInProvider
{
    public required ExternalProviderType Type { get; init; }

    /// <summary>The provider's name in the settings and its parameters (<c>{scheme}-client-id</c>, ...); also part of its callback address.</summary>
    public required string Scheme { get; init; }

    /// <summary>Name on the sign-in page; empty is the provider's own.</summary>
    public string? DisplayName { get; set; }

    /// <summary>Text of the provider's button, such as "Sign in with your company account"; empty is the name.</summary>
    public string? ButtonLabel { get; set; }

    /// <summary>Entra ID: the directory; without it the parameter <c>{scheme}-tenant-id</c> asks for it.</summary>
    public string? TenantId { get; set; }

    /// <summary>Auth0: the tenant domain; without it the parameter <c>{scheme}-domain</c> asks for it.</summary>
    public string? Domain { get; set; }

    public bool TrustEmail { get; set; }
}

public sealed partial class CoworkeeAppOptions
{
    private readonly List<CoworkeeSignInProvider> _signInProviders = [];

    /// <summary>The providers of <see cref="UseSignInProvider"/> and its one-liners.</summary>
    public IReadOnlyList<CoworkeeSignInProvider> SignInProviders => _signInProviders;

    /// <summary>
    /// Offers sign-in with a provider at the auth server. Its credentials are parameters (<c>{scheme}-client-id</c>, secret <c>{scheme}-client-secret</c>;
    /// Apple: client id, <c>-team-id</c>, <c>-key-id</c>, secret <c>-private-key</c>), e.g. from the user secrets. Running, the provider stays out until
    /// all its parameters are set; a deployment takes them as optional parameters (never prompted for), and a provider left empty is not shown. Apple, GitHub, Spotify and Discord need
    /// the Coworkee.Auth.OAuth package in the auth server. Keycloak has <see cref="UseKeycloak(Action{CoworkeeKeycloakOptions}?)"/>.
    /// </summary>
    public CoworkeeAppOptions UseSignInProvider(ExternalProviderType type, string? scheme = null, Action<CoworkeeSignInProvider>? configure = null)
    {
        if (type is ExternalProviderType.Keycloak or ExternalProviderType.OpenIdConnect)
        {
            throw new ArgumentException($"{type} is no provider with credentials alone; Keycloak has UseKeycloak.", nameof(type));
        }

        scheme = (scheme ?? type.ToString()).ToLowerInvariant();
        if (scheme is "keycloak" || !SignInMethodKeys.IsNewScheme(scheme))
        {
            throw new ArgumentException($"'{scheme}' is no scheme for a sign-in provider: lower case letters, digits and hyphens, starting with a letter, 2 to 50 characters; not '{SignInMethodKeys.Password}' or 'keycloak'.", nameof(scheme));
        }

        var provider = new CoworkeeSignInProvider { Type = type, Scheme = scheme };
        configure?.Invoke(provider);
        _signInProviders.RemoveAll(p => p.Scheme == scheme);
        _signInProviders.Add(provider);
        return this;
    }

    public CoworkeeAppOptions UseGoogleSignIn(string scheme = "google") => UseSignInProvider(ExternalProviderType.Google, scheme);

    public CoworkeeAppOptions UseMicrosoftSignIn(string scheme = "microsoft") => UseSignInProvider(ExternalProviderType.Microsoft, scheme);

    /// <summary>Entra ID of one directory: <paramref name="tenantId"/>, or the parameter <c>{scheme}-tenant-id</c>.</summary>
    public CoworkeeAppOptions UseEntraIdSignIn(string scheme = "entraid", string? tenantId = null) =>
        UseSignInProvider(ExternalProviderType.EntraId, scheme, p => p.TenantId = tenantId);

    public CoworkeeAppOptions UseLinkedInSignIn(string scheme = "linkedin") => UseSignInProvider(ExternalProviderType.LinkedIn, scheme);

    /// <summary>Auth0 of one tenant: <paramref name="domain"/>, or the parameter <c>{scheme}-domain</c>.</summary>
    public CoworkeeAppOptions UseAuth0SignIn(string scheme = "auth0", string? domain = null) =>
        UseSignInProvider(ExternalProviderType.Auth0, scheme, p => p.Domain = domain);

    public CoworkeeAppOptions UseAppleSignIn(string scheme = "apple") => UseSignInProvider(ExternalProviderType.Apple, scheme);

    public CoworkeeAppOptions UseGitHubSignIn(string scheme = "github") => UseSignInProvider(ExternalProviderType.GitHub, scheme);

    public CoworkeeAppOptions UseSpotifySignIn(string scheme = "spotify") => UseSignInProvider(ExternalProviderType.Spotify, scheme);

    public CoworkeeAppOptions UseDiscordSignIn(string scheme = "discord") => UseSignInProvider(ExternalProviderType.Discord, scheme);
}
