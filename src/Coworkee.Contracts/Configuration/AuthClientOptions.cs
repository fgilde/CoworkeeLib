namespace Coworkee.Contracts.Configuration;

public sealed class AuthClientOptions
{
    public required string ClientId { get; set; }

    public string? DisplayName { get; set; }

    public string? ClientSecret { get; set; }

    public List<string> RedirectUris { get; set; } = [];

    public List<string> PostLogoutRedirectUris { get; set; } = [];

    public List<string> Scopes { get; set; } = [];

    /// <summary>Home address of the app; the app launcher of the auth server links there.</summary>
    public string? ClientUri { get; set; }

    /// <summary>Logo in the app launcher, an absolute address; without one the launcher shows the logo of the account pages.</summary>
    public string? LogoUrl { get; set; }

    public string? Description { get; set; }

    public bool ShowInLauncher { get; set; } = true;

    /// <summary>Only administrators of the system organisation may sign in, e.g. for tools that see every organisation's data (Kibana).</summary>
    public bool SystemAdministratorsOnly { get; set; }

    /// <summary>Only users who hold this permission may sign in (in any organisation), e.g. for tools of users without a login of their own (the PDF tools).</summary>
    public string? Permission { get; set; }

    /// <summary>Someone signed in as another user ("Log in as") may use this client as that user; other clients refuse him (<c>access_denied</c>).</summary>
    public bool AllowImpersonation { get; set; }
}
