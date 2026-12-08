using Coworkee.Contracts.Extraction;
using Coworkee.Core.Results;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Extraction;

/// <summary>Opens a document as the current user, reads its text and extracts the schema's values: the steps of the job, of a direct extraction and of the import.</summary>
internal sealed class ExtractionRunner(IServiceProvider services, IDocumentTextReader reader, IDocumentDataExtractor extractor)
{
    public static readonly Error UnknownKind = Error.NotFound("extraction.unknown_source", "Documents of this kind cannot be read.");

    public static readonly Error NotFound = Error.NotFound("extraction.not_found", "There is no such document, or you may not read it.");

    public IDocumentSourceResolver? Resolver(string kind) => services.GetKeyedService<IDocumentSourceResolver>(kind);

    /// <summary>Whether the current user may read the document; false for an unknown kind.</summary>
    public async Task<bool> CanReadAsync(DocumentSource source, CancellationToken cancellationToken) =>
        Resolver(source.Kind) is { } resolver && await resolver.CanReadAsync(source.Id, cancellationToken);

    public async Task<Result<DocumentContent>> OpenAsync(DocumentSource source, CancellationToken cancellationToken)
    {
        if (Resolver(source.Kind) is not { } resolver)
        {
            return UnknownKind;
        }

        var content = await resolver.OpenAsync(source.Id, cancellationToken);
        return content.IsSuccess || content.Error!.Kind != ErrorKind.NotFound ? content : NotFound;
    }

    public async Task<Result<DocumentExtraction>> RunAsync(DocumentSource source, ExtractionSchema schema, ExtractionOptions? options, CancellationToken cancellationToken)
    {
        var content = await OpenAsync(source, cancellationToken);
        if (!content.IsSuccess)
        {
            return content.Error!;
        }

        var result = await RunAsync(content.Value, schema, options, cancellationToken);
        return result.IsSuccess ? result.Value with { SourceKind = source.Kind, SourceId = source.Id } : result;
    }

    public async Task<Result<DocumentExtraction>> RunAsync(DocumentContent content, ExtractionSchema schema, ExtractionOptions? options, CancellationToken cancellationToken)
    {
        if (!await extractor.IsAvailableAsync(cancellationToken))
        {
            return Error.Forbidden("extraction.ai_unavailable", "No AI model is configured; an administrator sets one up under AI settings.");
        }

        var text = await reader.ReadAsync(content, cancellationToken);
        return await extractor.ExtractAsync(content, text, schema, options, cancellationToken);
    }
}
