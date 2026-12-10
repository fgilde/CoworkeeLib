using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;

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

    /// <summary>Every policy an endpoint is limited by: the one of <c>RequireRateLimiting</c> and those <see cref="RequireCoworkeeRateLimits{TBuilder}"/> added.</summary>
    public static IReadOnlyList<string> RateLimitPolicies(this Endpoint endpoint) =>
        [.. new[] { endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName }.OfType<string>(),
            .. endpoint.Metadata.GetMetadata<AdditionalRateLimitPolicies>()?.Names ?? []];
}

/// <summary>The policies of an endpoint beyond the first (<see cref="RateLimitingEndpointExtensions.RequireCoworkeeRateLimits{TBuilder}"/>).</summary>
internal sealed record AdditionalRateLimitPolicies(string[] Names);
