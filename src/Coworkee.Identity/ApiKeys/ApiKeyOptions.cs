namespace Coworkee.Identity.ApiKeys;

/// <summary>Section Coworkee:ApiKeys.</summary>
public sealed class ApiKeyOptions
{
    public const string Section = "Coworkee:ApiKeys";

    /// <summary>Keys a user may have that are neither revoked nor expired.</summary>
    public int MaxActivePerUser { get; set; } = 20;

    /// <summary>Keys the app host hands to tools of the system, by key name (<c>Coworkee:ApiKeys:Provisioned:n8n:Secret</c>); the migrations keep them.</summary>
    public Dictionary<string, ProvisionedApiKey> Provisioned { get; set; } = new(StringComparer.Ordinal);

    /// <summary>Permissions a publishable key may carry besides the <c>.View</c> permissions outside <see cref="PublishableDeniedGroups"/>.</summary>
    public List<string> PublishableScopes { get; set; } = [];

    /// <summary>Permission groups whose <c>.View</c> permissions publishable keys never carry: administration and personal data (mail recipients and contents) stay out of public pages.</summary>
    public List<string> PublishableDeniedGroups { get; set; } = ["Identity", "ApiKeys", "Settings", "Audit", "Backups", "Features", "RateLimits", "Retention", "Jobs", "Ai", "Mail"];
}
