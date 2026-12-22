namespace Coworkee.Contracts.Identity;

/// <summary>
/// What an OAuth MCP client (ChatGPT, Claude) asks for, from the auth server's metadata: <paramref name="Issuer"/> is the base URL of the authorization
/// server, <paramref name="Scopes"/> the API scope and <c>offline_access</c>, <paramref name="OidcScopes"/> those of OpenID Connect.
/// <paramref name="ClientId"/>: the client the auth server created for MCP clients, when it exists; <paramref name="RegistrationUrl"/>: set while clients may
/// register themselves (RFC 7591).
/// </summary>
public sealed record McpOAuthDto(
    string Issuer,
    string AuthorizationUrl,
    string TokenUrl,
    string UserInfoUrl,
    string DiscoveryUrl,
    IReadOnlyList<string> Scopes,
    IReadOnlyList<string> OidcScopes,
    string? ClientId,
    string? RegistrationUrl);
