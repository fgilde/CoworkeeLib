using Coworkee.Contracts.RateLimiting;

namespace Coworkee.Client.Blazor.RateLimiting;

/// <summary>The rate limit rules and the route catalogue of the API host (<c>api/v1/rate-limits</c>, permission <see cref="RateLimitPermissions.Manage"/>, system tenant).</summary>
public interface IRateLimitsApi
{
    Task<IReadOnlyList<RateLimitRuleDto>> GetRulesAsync(CancellationToken cancellationToken = default);

    /// <summary>Whether rate limiting is on (<c>Coworkee:RateLimiting:Enabled</c>).</summary>
    Task<RateLimitingStatusDto> GetStatusAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<RateLimitRouteDto>> GetRoutesAsync(CancellationToken cancellationToken = default);

    /// <summary>Read-only for the request log (permission <c>Audit.Requests</c>, system tenant): every route with the limits a caller without audience gets, no rules.</summary>
    Task<IReadOnlyList<RateLimitRouteDto>> GetEffectiveAsync(CancellationToken cancellationToken = default);

    Task<RateLimitRuleDto> CreateAsync(RateLimitRuleRequest rule, CancellationToken cancellationToken = default);

    Task<RateLimitRuleDto> UpdateAsync(Guid id, RateLimitRuleRequest rule, CancellationToken cancellationToken = default);

    /// <summary>Changes the values of a built-in rule (its target stays, no audience).</summary>
    Task<RateLimitRuleDto> UpdateBuiltInAsync(string name, RateLimitRuleRequest rule, CancellationToken cancellationToken = default);

    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Back to the library or configuration values; all built-in rules when <paramref name="name"/> is null.</summary>
    Task ResetBuiltInAsync(string? name, CancellationToken cancellationToken = default);

    /// <summary>Per limit the rule a user (null: anonymous) gets on a route.</summary>
    Task<IReadOnlyList<RateLimitRuleDto>> PreviewAsync(Guid? userId, string route, string? method, CancellationToken cancellationToken = default);
}
