using Coworkee.Client.Blazor.Api;
using Coworkee.Contracts.Monitoring;

namespace Coworkee.Client.Blazor.Monitoring;

internal sealed class EnvironmentApi(HttpClient http) : ApiClientBase(http), IEnvironmentApi
{
    private const string Root = "api/v1/admin/environment";

    public Task<EnvironmentListingDto> GetAsync(CancellationToken ct = default) => GetAsync<EnvironmentListingDto>(Root, ct);

    public Task<EnvironmentValueDto> GetValueAsync(EnvironmentResourceKind kind, string resource, string name, string purpose, CancellationToken ct = default) =>
        SendAsync<EnvironmentValueDto>(HttpMethod.Post, $"{Root}/{Uri.EscapeDataString(resource)}/value", new EnvironmentValueRequest(name, purpose, kind), ct);
}
