using Coworkee.Application.Authorization;
using Coworkee.Contracts.Extraction;
using Coworkee.Core.Results;
using Coworkee.OData.Transfer;
using Coworkee.OData.Transfer.Import;
using Microsoft.AspNetCore.StaticFiles;

namespace Coworkee.Extraction;

/// <summary>
/// PDFs and pictures in the import wizard for users with Extraction.Run while an AI model is configured: the document is extracted with the import's
/// schema (<c>ExtractionSchema.OfAsync</c>), its records become the rows. Without the text extraction server only what the AI reads itself is offered.
/// </summary>
internal sealed class ImportDocumentReader(IServiceProvider services, ExtractionRunner runner, IDocumentTextReader reader, IPermissionChecker permissions) : IImportDocumentReader
{
    private static readonly FileExtensionContentTypeProvider ContentTypes = new();

    public async Task<IReadOnlyList<string>> ExtensionsAsync(CancellationToken cancellationToken)
    {
        if (services.GetService(typeof(Application.Ai.IAiStructuredGenerator)) is not Application.Ai.IAiStructuredGenerator ai
            || !await ai.IsAvailableAsync(cancellationToken) || !await permissions.IsGrantedAsync(ExtractionPermissions.Run, cancellationToken))
        {
            return [];
        }

        var extensions = new List<string>();
        foreach (var extension in ImportFileReader.DocumentExtensions)
        {
            var type = ContentType(extension);
            if (reader.ReadsWithOcr || (reader.IsAvailable && extension == ".pdf") || await ai.ReadsAsync(type, cancellationToken))
            {
                extensions.Add(extension);
            }
        }

        return extensions;
    }

    public async Task<Result<ImportTable>> ReadAsync(ODataImportRegistration import, string fileName, byte[] content, CancellationToken cancellationToken)
    {
        var schema = await ExtractionSchema.OfAsync(import, services, cancellationToken);
        var extraction = await runner.RunAsync(new DocumentContent(fileName, ContentType(Path.GetExtension(fileName)), content), schema, null, cancellationToken);
        if (!extraction.IsSuccess)
        {
            return Error.Validation("file", extraction.Error!.Message);
        }

        var table = ExtractionRows.ToTable(extraction.Value);
        return table.Rows.Count > 0 ? table : Error.Validation("file", "No records were found in the document.");
    }

    private static string ContentType(string extension) => ContentTypes.TryGetContentType("x" + extension, out var type) ? type : "application/octet-stream";
}
