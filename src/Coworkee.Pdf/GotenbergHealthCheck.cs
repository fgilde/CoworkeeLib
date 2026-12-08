using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace Coworkee.Pdf;

/// <summary>Gotenberg's <c>/health</c>; listed on the admin page Services as "gotenberg". Not reachable is degraded: only PDFs fail meanwhile.</summary>
internal sealed class GotenbergHealthCheck(IHttpClientFactory clients, IOptions<PdfOptions> options) : IHealthCheck
{
    public const string Name = "gotenberg";

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        if (!Uri.TryCreate(options.Value.GotenbergUrl, UriKind.Absolute, out var address))
        {
            return HealthCheckResult.Degraded("No Gotenberg address is configured.");
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            using var response = await clients.CreateClient(GotenbergPdfRenderer.HttpClientName).GetAsync(new Uri(address, "health"), timeout.Token);
            return response.IsSuccessStatusCode ? HealthCheckResult.Healthy() : HealthCheckResult.Degraded($"Gotenberg at {address.Authority} answered {(int)response.StatusCode}.");
        }
        catch (Exception exception) when (exception is HttpRequestException || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return HealthCheckResult.Degraded($"Gotenberg at {address.Authority} does not answer.");
        }
    }
}
