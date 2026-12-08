using Coworkee.Contracts.Extraction;
using Coworkee.Core.Results;

namespace Coworkee.Extraction;

/// <summary>
/// Extracts the values of a schema from a document with the app's AI model (structured output): the text page by page and, when the model reads
/// files of its kind, the file itself. Long documents go in parts that are merged; a part that fails becomes a warning.
/// </summary>
public interface IDocumentDataExtractor
{
    /// <summary>Whether an AI model is configured.</summary>
    Task<bool> IsAvailableAsync(CancellationToken cancellationToken);

    /// <summary>
    /// The extraction (<see cref="ExtractionStatus.Done"/>, not stored) from <paramref name="text"/> and <paramref name="content"/>; an error when no AI model
    /// is configured, the document has nothing the AI can read, or no part could be extracted.
    /// </summary>
    Task<Result<DocumentExtraction>> ExtractAsync(DocumentContent content, DocumentText text, ExtractionSchema schema, ExtractionOptions? options, CancellationToken cancellationToken);
}
