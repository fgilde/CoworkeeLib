using Microsoft.AspNetCore.Builder;

namespace Coworkee.AspNetCore.RateLimiting;

public static class RateLimitingEndpointExtensions
{
    /// <summary>Limits the endpoints with a policy of <see cref="CoworkeeRateLimitOptions.Policies"/>; nothing happens while rate limiting is disabled.</summary>
    public static TBuilder RequireCoworkeeRateLimit<TBuilder>(this TBuilder builder, string policy)
        where TBuilder : IEndpointConventionBuilder => builder.RequireRateLimiting(policy);

    /// <summary>Limits the endpoints with several policies at once, e.g. per IP address and per page origin; every request counts against each.</summary>
    public static TBuilder RequireCoworkeeRateLimits<TBuilder>(this TBuilder builder, params string[] policies)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentOutOfRangeException.ThrowIfZero(policies.Length);
        builder.RequireRateLimiting(policies[0]);
        if (policies.Length > 1)
        {
            builder.WithMetadata(new AdditionalRateLimitPolicies(policies[1..]));
        }

        return builder;
    }
}

/// <summary>The policies of an endpoint beyond the first (<see cref="RateLimitingEndpointExtensions.RequireCoworkeeRateLimits{TBuilder}"/>).</summary>
internal sealed record AdditionalRateLimitPolicies(string[] Names);
