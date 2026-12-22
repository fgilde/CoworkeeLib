namespace Coworkee.Contracts.Identity;

/// <summary>
/// An OpenID Connect client ("public" or "confidential", consent "implicit" or "explicit"); <paramref name="Managed"/> ones come from the
/// configuration and change only there. Service clients (grant <see cref="ClientGrantTypes.ClientCredentials"/>) get the permissions of
/// <paramref name="Roles"/> and <paramref name="Permissions"/>. Clients with <paramref name="ShowInLauncher"/> and a <paramref name="ClientUri"/> appear as
/// tiles in the app launcher of the auth server. <paramref name="Registration"/>: the client registered itself (RFC 7591), when and for which hosts.
/// </summary>
public sealed record ClientDto(
    Guid Id, string ClientId, string? DisplayName, string ClientType, string ConsentType, IReadOnlyList<string> RedirectUris,
    IReadOnlyList<string> PostLogoutRedirectUris, IReadOnlyList<string> GrantTypes, IReadOnlyList<string> Scopes, bool Managed,
    IReadOnlyList<Guid> Roles, IReadOnlyList<string> Permissions, string? ClientUri = null, string? LogoUrl = null, string? Description = null,
    bool ShowInLauncher = false, ClientRegistrationDto? Registration = null);

/// <param name="Origin">The hosts of its redirect URIs, e.g. <c>chatgpt.com</c>.</param>
/// <param name="Adopted">An administrator changed it: the retention keeps it.</param>
public sealed record ClientRegistrationDto(DateTimeOffset RegisteredAt, string Origin, bool Adopted = false);
