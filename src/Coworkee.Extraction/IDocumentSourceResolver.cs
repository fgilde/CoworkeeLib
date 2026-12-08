using Coworkee.Core.Results;

namespace Coworkee.Extraction;

/// <summary>
/// Opens the documents of one source kind for the current user, registered keyed by the kind: <c>services.AddDocumentSource&lt;T&gt;("hub-document")</c>.
/// Both methods check that the current user may read the document; a document he may not read is not found.
/// </summary>
public interface IDocumentSourceResolver
{
    /// <summary>The bytes, name and content type of the document, or why it cannot be opened.</summary>
    Task<Result<DocumentContent>> OpenAsync(string id, CancellationToken cancellationToken);

    /// <summary>Whether the current user may read the document; asked for every read of its extractions and realtime topic. The default opens it.</summary>
    async Task<bool> CanReadAsync(string id, CancellationToken cancellationToken) => (await OpenAsync(id, cancellationToken)).IsSuccess;
}
