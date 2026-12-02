namespace Coworkee.Contracts.ApiDocs;

/// <summary>Who may read the API docs (reference UIs, developer portal, SDKs): <see cref="DeveloperPortalAccess"/> values.</summary>
public static class DeveloperSettings
{
    public const string PortalAccess = "Developer.PortalAccess";
}

public static class DeveloperPortalAccess
{
    /// <summary>Signed in with <see cref="ApiDocsPermissions.View"/> (the default).</summary>
    public const string SignedIn = "SignedIn";

    /// <summary>Everyone, signed in or not; trying requests out without a sign-in needs an API key.</summary>
    public const string Public = "Public";

    public static readonly IReadOnlyList<string> All = [SignedIn, Public];
}
