using Coworkee.Core.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.AspNetCore.RateLimiting;

/// <summary>
/// Counts work that does not come as a request of its own against a policy of <see cref="CoworkeeRateLimitOptions.Policies"/>, in the same counter as its
/// endpoints (the chat's @AI against <see cref="CoworkeeRateLimitOptions.Ai"/>, the assistant's quota). Rules for all routes do not count here.
/// </summary>
public static class RateLimitPolicyCounter
{
    /// <summary>Counts one call of <paramref name="caller"/>; null when allowed, else how long to wait.</summary>
    public static async Task<TimeSpan?> AcquireAsync(IServiceProvider services, string policy, ICurrentUser caller, CancellationToken cancellationToken)
    {
        if (services.GetService<IOptions<CoworkeeRateLimitOptions>>()?.Value.Enabled != true
            || services.GetService<IRateLimitRuleSource>() is not { } source || services.GetService<IRateLimitCounters>() is not { } counters)
        {
            return null;
        }

        var rules = await source.GetAsync(cancellationToken);
        foreach (var candidates in rules.Match(null, policy, null, allRoutes: false))
        {
            var audience = caller.UserId is { } userId && candidates.Any(r => r.HasAudience)
                ? await RateLimitAudience.GetAsync(services, caller.TenantId, userId, cancellationToken)
                : null;
            if (RateLimitRuleSet.MostGenerous(candidates, audience) is { } rule
                && await counters.AcquireAsync(CoworkeeRateLimitMiddleware.CounterKey(rule, caller, null), rule, cancellationToken) is { Allowed: false } lease)
            {
                return lease.Reset;
            }
        }

        return null;
    }
}
