using System.Text.Json;
using Coworkee.Contracts.Extraction;

namespace Coworkee.Client.Blazor.Extraction;

/// <summary>The document extraction API (<c>/api/v1/extractions</c>) of the Coworkee.Extraction module.</summary>
public interface IExtractionApi
{
    /// <summary>Whether an AI model and the text extraction server are configured, and what the user may do.</summary>
    Task<ExtractionAvailabilityDto> StatusAsync(CancellationToken cancellationToken = default);

    /// <summary>The stored extraction of a document with the schema; null when nothing was extracted yet.</summary>
    Task<DocumentExtraction?> GetAsync(string sourceKind, string sourceId, string schemaKey, CancellationToken cancellationToken = default);

    /// <summary>Queues an extraction; without <paramref name="again"/> an existing one is returned as it is.</summary>
    Task<DocumentExtraction> StartAsync(string sourceKind, string sourceId, string schemaKey, bool again = false, CancellationToken cancellationToken = default);

    /// <summary>Keeps corrected values next to the extracted ones, with the reviewer and the time.</summary>
    Task<DocumentExtraction> SaveCorrectionsAsync(string sourceKind, string sourceId, string schemaKey, JsonElement values, CancellationToken cancellationToken = default);
}
