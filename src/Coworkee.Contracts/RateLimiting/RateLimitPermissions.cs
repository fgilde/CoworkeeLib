namespace Coworkee.Contracts.RateLimiting;

public static class RateLimitPermissions
{
    public const string GroupName = "RateLimits";

    /// <summary>See and change the rate limit rules of every route; only in the system tenant (the rules hold for every tenant).</summary>
    public const string Manage = "RateLimits.Manage";
}
