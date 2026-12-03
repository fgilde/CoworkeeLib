using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Settings;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.Settings;

internal sealed class ConfiguredServiceSource(IOptionsMonitor<CoworkeeServicesOptions> options, IHttpClientFactory clients, HybridCache cache, TimeProvider time) : IServiceSource
{
    public const string Client = "Coworkee.Services";

    /// <summary>The dashboard is asked at most this often and waits at most <see cref="DashboardTimeout"/>: it must never slow the page down.</summary>
    internal static readonly TimeSpan DashboardCache = TimeSpan.FromSeconds(30);

    internal static readonly TimeSpan DashboardTimeout = TimeSpan.FromSeconds(1.5);

    private static readonly HybridCacheEntryOptions DashboardEntry = new() { Expiration = DashboardCache, LocalCacheExpiration = DashboardCache };

    public string Name => "app";

    public async Task<IReadOnlyList<ServiceDto>> GetAsync(CancellationToken cancellationToken)
    {
        var probes = options.CurrentValue
            .Where(s => Contracts.WebAddress.IsWeb(s.Value.Url))
            .OrderBy(s => s.Key, StringComparer.OrdinalIgnoreCase)
            .Select(async s => ToDto(s.Key, s.Value, string.Equals(s.Key, CoworkeeServicesOptions.Dashboard, StringComparison.OrdinalIgnoreCase)
                ? await cache.GetOrCreateAsync("coworkee:services:dashboard:" + s.Value.Url, s.Value, (service, token) => new ValueTask<ServiceHealth>(ProbeAsync(service, DashboardTimeout, token)),
                    DashboardEntry, cancellationToken: cancellationToken)
                : await ProbeAsync(s.Value, ServiceSourceTimeouts.Request, cancellationToken)));
        return await Task.WhenAll(probes);
    }

    /// <summary>
    /// The client of the probes. A probe reports the state, so it runs without the app's resilience handlers (the service defaults add retries and a
    /// circuit breaker to every client): while the tools start, failing probes opened the breaker and every later probe threw, the whole source then
    /// read "did not answer".
    /// </summary>
    internal static void AddProbeClient(IServiceCollection services) =>
        // what RemoveAllResilienceHandlers of Microsoft.Extensions.Http.Resilience does, without taking that package (the app brings the handlers)
        services.AddHttpClient(Client)
            .ConfigureAdditionalHttpMessageHandlers(static (handlers, _) =>
            {
                foreach (var handler in handlers.Where(h => h.GetType().FullName == ResilienceHandler).ToList())
                {
                    handlers.Remove(handler);
                }
            })
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });

    internal const string ResilienceHandler = "Microsoft.Extensions.Http.Resilience.ResilienceHandler";

    public Task<ServiceDto?> FindAsync(string name, CancellationToken cancellationToken) =>
        Task.FromResult(options.CurrentValue
            .Where(s => string.Equals(s.Key, name, StringComparison.OrdinalIgnoreCase) && Contracts.WebAddress.IsWeb(s.Value.Url))
            .Select(s => ToDto(s.Key, s.Value, ServiceHealth.Unknown))
            .FirstOrDefault());

    private static ServiceDto ToDto(string name, CoworkeeServiceOptions service, ServiceHealth health) =>
        new(name, service.Title ?? name, service.Url!, health);

    private async Task<ServiceHealth> ProbeAsync(CoworkeeServiceOptions service, TimeSpan limit, CancellationToken cancellationToken)
    {
        using var timeout = ServiceSourceTimeouts.Limit(limit, time, cancellationToken);
        var url = service.HealthPath is { Length: > 0 } path ? new Uri(new Uri(service.Url!), path) : new Uri(service.Url!);
        try
        {
            using var response = await clients.CreateClient(Client).GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            var up = service.HealthPath is { Length: > 0 } ? response.IsSuccessStatusCode : (int)response.StatusCode < 500;
            return up ? ServiceHealth.Healthy : ServiceHealth.Unhealthy;
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return ServiceHealth.Unreachable;
        }
    }
}
