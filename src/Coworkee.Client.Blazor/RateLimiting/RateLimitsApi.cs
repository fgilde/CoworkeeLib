using Coworkee.Client.Blazor.Api;
using Coworkee.Contracts.RateLimiting;

namespace Coworkee.Client.Blazor.RateLimiting;

internal sealed class RateLimitsApi(HttpClient http) : ApiClientBase(http), IRateLimitsApi
{
    private const string Root = "api/v1/rate-limits";

    public async Task<IReadOnlyList<RateLimitRuleDto>> GetRulesAsync(CancellationToken cancellationToken = default) =>
        await GetAsync<RateLimitRuleDto[]>(Root, cancellationToken);

    public Task<RateLimitingStatusDto> GetStatusAsync(CancellationToken cancellationToken = default) =>
        GetAsync<RateLimitingStatusDto>($"{Root}/status", cancellationToken);

    public async Task<IReadOnlyList<RateLimitRouteDto>> GetRoutesAsync(CancellationToken cancellationToken = default) =>
        await GetAsync<RateLimitRouteDto[]>($"{Root}/routes", cancellationToken);

    public async Task<IReadOnlyList<RateLimitRouteDto>> GetEffectiveAsync(CancellationToken cancellationToken = default) =>
        await GetAsync<RateLimitRouteDto[]>($"{Root}/routes/effective", cancellationToken);

    public Task<RateLimitRuleDto> CreateAsync(RateLimitRuleRequest rule, CancellationToken cancellationToken = default) =>
        SendAsync<RateLimitRuleDto>(HttpMethod.Post, Root, rule, cancellationToken);

    public Task<RateLimitRuleDto> UpdateAsync(Guid id, RateLimitRuleRequest rule, CancellationToken cancellationToken = default) =>
        SendAsync<RateLimitRuleDto>(HttpMethod.Put, $"{Root}/{id}", rule, cancellationToken);

    public Task<RateLimitRuleDto> UpdateBuiltInAsync(string name, RateLimitRuleRequest rule, CancellationToken cancellationToken = default) =>
        SendAsync<RateLimitRuleDto>(HttpMethod.Put, $"{Root}/built-in/{Uri.EscapeDataString(name)}", rule, cancellationToken);

    public Task DeleteAsync(Guid id, CancellationToken cancellationToken = default) => SendAsync(HttpMethod.Delete, $"{Root}/{id}", null, cancellationToken);

    public Task ResetBuiltInAsync(string? name, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Delete, name is null ? $"{Root}/built-in" : $"{Root}/built-in/{Uri.EscapeDataString(name)}", null, cancellationToken);

    public async Task<IReadOnlyList<RateLimitRuleDto>> PreviewAsync(Guid? userId, string route, string? method, CancellationToken cancellationToken = default) =>
        await GetAsync<RateLimitRuleDto[]>(
            $"{Root}/preview?route={Uri.EscapeDataString(route)}{(userId is { } id ? $"&userId={id}" : null)}{(method is null ? null : $"&method={Uri.EscapeDataString(method)}")}",
            cancellationToken);
}
