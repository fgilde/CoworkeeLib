using Coworkee.Contracts.RateLimiting;

namespace Coworkee.AspNetCore.RateLimiting;

public sealed class RateLimitRule
{
    public int PermitLimit { get; set; } = 100;

    public RateLimitPartition Partition { get; set; } = RateLimitPartition.Caller;

    public TimeSpan Window { get; set; } = TimeSpan.FromMinutes(1);
}
