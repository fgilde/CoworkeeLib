using System.Text.Json;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Extraction;
using Coworkee.Core.Results;

namespace Coworkee.Extraction;

/// <summary>
/// The entry point for apps: extract a document now, or in the background with the result stored next to the document, read it, correct it, extract it
/// again. Every call runs as a request of the current user (permissions Extraction.View, Run or Correct, and his access to the document).
/// </summary>
public interface IDocumentExtractionService
{
    /// <summary>Extracts now and returns the result without storing it; waits for the AI.</summary>
    Task<Result<DocumentExtraction>> ExtractAsync(DocumentSource source, ExtractionSchema schema, ExtractionOptions? options = null, CancellationToken cancellationToken = default);

    /// <summary>Queues the extraction (stored under <see cref="ExtractionSchema.EffectiveKey"/>) and returns it queued, or the one stored already.</summary>
    Task<Result<DocumentExtraction>> StartAsync(DocumentSource source, ExtractionSchema schema, ExtractionOptions? options = null, CancellationToken cancellationToken = default);

    Task<Result<DocumentExtraction>> GetAsync(DocumentSource source, string schemaKey, bool includeText = false, CancellationToken cancellationToken = default);

    Task<Result<DocumentExtraction>> SaveCorrectionsAsync(DocumentSource source, string schemaKey, JsonElement values, CancellationToken cancellationToken = default);

    /// <summary>Extracts a stored extraction again with its schema; its corrections go.</summary>
    Task<Result<DocumentExtraction>> ReextractAsync(DocumentSource source, string schemaKey, ExtractionOptions? options = null, CancellationToken cancellationToken = default);
}

internal sealed class DocumentExtractionService(IDispatcher dispatcher) : IDocumentExtractionService
{
    public Task<Result<DocumentExtraction>> ExtractAsync(DocumentSource source, ExtractionSchema schema, ExtractionOptions? options = null, CancellationToken cancellationToken = default) =>
        dispatcher.SendAsync(new ExtractDocumentQuery(source, schema, options), cancellationToken);

    public Task<Result<DocumentExtraction>> StartAsync(DocumentSource source, ExtractionSchema schema, ExtractionOptions? options = null, CancellationToken cancellationToken = default) =>
        dispatcher.SendAsync(new StartDocumentExtractionCommand(source, schema.EffectiveKey, Options: options, Schema: schema), cancellationToken);

    public Task<Result<DocumentExtraction>> GetAsync(DocumentSource source, string schemaKey, bool includeText = false, CancellationToken cancellationToken = default) =>
        dispatcher.SendAsync(new GetDocumentExtractionQuery(source.Kind, source.Id, schemaKey, includeText), cancellationToken);

    public Task<Result<DocumentExtraction>> SaveCorrectionsAsync(DocumentSource source, string schemaKey, JsonElement values, CancellationToken cancellationToken = default) =>
        dispatcher.SendAsync(new SaveExtractionCorrectionsCommand(source, schemaKey, values), cancellationToken);

    public Task<Result<DocumentExtraction>> ReextractAsync(DocumentSource source, string schemaKey, ExtractionOptions? options = null, CancellationToken cancellationToken = default) =>
        dispatcher.SendAsync(new StartDocumentExtractionCommand(source, schemaKey, Again: true, Options: options), cancellationToken);
}
