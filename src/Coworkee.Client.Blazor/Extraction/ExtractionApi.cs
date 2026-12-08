using System.Text.Json;
using Coworkee.Client.Blazor.Api;
using Coworkee.Contracts.Extraction;

namespace Coworkee.Client.Blazor.Extraction;

internal sealed class ExtractionApi(HttpClient http) : ApiClientBase(http), IExtractionApi
{
    private const string Root = "api/v1/extractions";

    public Task<ExtractionAvailabilityDto> StatusAsync(CancellationToken cancellationToken = default) => GetAsync<ExtractionAvailabilityDto>($"{Root}/status", cancellationToken);

    public async Task<DocumentExtraction?> GetAsync(string sourceKind, string sourceId, string schemaKey, CancellationToken cancellationToken = default)
    {
        try
        {
            return await GetAsync<DocumentExtraction>(Url(sourceKind, sourceId, schemaKey), cancellationToken);
        }
        catch (ApiException exception) when (exception.Code == "extraction.none")
        {
            return null;
        }
    }

    public Task<DocumentExtraction> StartAsync(string sourceKind, string sourceId, string schemaKey, bool again = false, CancellationToken cancellationToken = default) =>
        SendAsync<DocumentExtraction>(HttpMethod.Post, Url(sourceKind, sourceId, schemaKey) + (again ? "&again=true" : string.Empty), null, cancellationToken);

    public Task<DocumentExtraction> SaveCorrectionsAsync(string sourceKind, string sourceId, string schemaKey, JsonElement values, CancellationToken cancellationToken = default) =>
        SendAsync<DocumentExtraction>(HttpMethod.Put, $"{Root}/{Uri.EscapeDataString(sourceKind)}/{Uri.EscapeDataString(sourceId)}/corrections?schema={Uri.EscapeDataString(schemaKey)}",
            new SaveExtractionCorrectionsRequest(values), cancellationToken);

    private static string Url(string sourceKind, string sourceId, string schemaKey) =>
        $"{Root}/{Uri.EscapeDataString(sourceKind)}/{Uri.EscapeDataString(sourceId)}?schema={Uri.EscapeDataString(schemaKey)}";
}
