using System.Text.Json;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Extraction;
using Coworkee.Core.Results;

namespace Coworkee.Extraction;

/// <summary>Whether extraction can run (an AI model, the text extraction server, OCR) and what the current user may do; the client shows or hides the feature with it.</summary>
[AiTool(Exclude = true)]
public sealed record GetExtractionAvailabilityQuery : IQuery<Result<ExtractionAvailabilityDto>>;

/// <summary>The data extracted from a document (source kind, e.g. file, and its id) with a schema key; not found while nobody extracted it.</summary>
[RequiresPermission(ExtractionPermissions.View)]
[AiTool("The data extracted from a document with a schema: the values, how sure the AI was of each and where it found them. Source kind file is a stored file.")]
public sealed record GetDocumentExtractionQuery(string SourceKind, string SourceId, string Schema, bool IncludeText = false) : IQuery<Result<DocumentExtraction>>;

/// <summary>
/// Extracts a document in the background and stores the result; the document's realtime topic tells when it is done. <paramref name="SchemaKey"/> names
/// a schema added with AddDocumentExtraction (or <c>auto</c>), unless code passes the <paramref name="Schema"/> itself. A stored extraction is
/// returned as it is unless <paramref name="Again"/> (corrections go with it).
/// </summary>
[RequiresPermission(ExtractionPermissions.Run)]
[AiTool(Exclude = true)]
public sealed record StartDocumentExtractionCommand(DocumentSource Source, string SchemaKey, bool Again = false, ExtractionOptions? Options = null, ExtractionSchema? Schema = null)
    : ICommand<Result<DocumentExtraction>>;

/// <summary>Keeps the reviewer's values next to the extracted ones and marks the extraction reviewed by the current user.</summary>
[RequiresPermission(ExtractionPermissions.Correct)]
[AiTool(Exclude = true)]
public sealed record SaveExtractionCorrectionsCommand(DocumentSource Source, string SchemaKey, JsonElement Values) : ICommand<Result<DocumentExtraction>>;

/// <summary>Extracts a document now and returns the result without storing it (for code; it waits for the AI).</summary>
[RequiresPermission(ExtractionPermissions.Run)]
[AiTool(Exclude = true)]
public sealed record ExtractDocumentQuery(DocumentSource Source, ExtractionSchema Schema, ExtractionOptions? Options = null) : IQuery<Result<DocumentExtraction>>;

/// <summary>The text of a document, page by page (pages start with "--- Page n ---"), cut after <see cref="MaxLength"/> characters.</summary>
[RequiresPermission(ExtractionPermissions.View)]
[AiTool("Reads the text of a document, e.g. a stored file (source kind file and the file's id), so you can answer questions about it.", Name = "read_document")]
public sealed record ReadDocumentTextQuery(string SourceKind, string SourceId) : IQuery<Result<string>>
{
    public const int MaxLength = 50_000;
}
