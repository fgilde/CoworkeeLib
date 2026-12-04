namespace Coworkee.Identity.ApiKeys;

/// <summary>Section Coworkee:ApiKeys.</summary>
public sealed class ApiKeyOptions
{
    public const string Section = "Coworkee:ApiKeys";

    /// <summary>Keys a user may have that are neither revoked nor expired.</summary>
    public int MaxActivePerUser { get; set; } = 20;

    /// <summary>Keys the app host hands to tools of the system, by key name (<c>Coworkee:ApiKeys:Provisioned:n8n:Secret</c>); the migrations keep them.</summary>
    public Dictionary<string, ProvisionedApiKey> Provisioned { get; set; } = new(StringComparer.Ordinal);
}
