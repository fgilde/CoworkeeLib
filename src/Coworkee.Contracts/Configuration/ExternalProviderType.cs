namespace Coworkee.Contracts.Configuration;

/// <summary>What kind of sign-in provider an <see cref="ExternalProviderOptions"/> is; decides the scheme the auth server registers and the fields the admin page asks for.</summary>
public enum ExternalProviderType
{
    /// <summary>Any OpenID Connect provider by its authority (the behaviour before provider types).</summary>
    OpenIdConnect = 0,
    Keycloak,
    Microsoft,
    EntraId,
    Google,
    Apple,
    LinkedIn,
    Auth0,
    GitHub,
    Spotify,
    Discord,
}
