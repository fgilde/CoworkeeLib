using Coworkee.Core.Results;

namespace Coworkee.OData.Transfer.Import;

/// <summary>
/// Reads documents the import cannot read itself (PDFs, pictures) into rows of the import's fields, e.g. by extracting their data with AI
/// (Coworkee.Extraction registers one). The import keeps the rows it read as JSON, so mapping, preview, planner and undo work as for a JSON file.
/// </summary>
public interface IImportDocumentReader
{
    /// <summary>The extensions it reads for the current user (of <see cref="ImportFileReader.DocumentExtensions"/>); empty when it cannot, e.g. without an AI model.</summary>
    Task<IReadOnlyList<string>> ExtensionsAsync(CancellationToken cancellationToken);

    /// <summary>The rows of the document, headed by the labels of the import's fields so that the column matcher maps them.</summary>
    Task<Result<ImportTable>> ReadAsync(ODataImportRegistration import, string fileName, byte[] content, CancellationToken cancellationToken);
}
