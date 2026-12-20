using System.Text.Json;
using System.Text.Json.Serialization;
using Coworkee.Contracts.Extraction;

namespace Coworkee.Contracts.DynamicEntities;

/// <summary>A document uploaded for the import of a set; its extraction runs under <see cref="SourceKind"/>, <see cref="SourceId"/> and <see cref="SchemaKey"/>.</summary>
/// <param name="OwnerId">The record the imported records belong to (an import inside a record's tab).</param>
public sealed record DynamicImportDocumentDto(Guid Id, string FileName, long Size, Guid? OwnerId, string SourceKind, string SourceId, string SchemaKey, DateTimeOffset CreatedAt);

/// <summary>What the import would do with the extracted values of <paramref name="Documents"/>.</summary>
/// <param name="KeyProperties">The properties that find an existing record (all must be equal); none: every row becomes a new record.</param>
/// <param name="Choices">Values picked by hand for texts no list value matched.</param>
public sealed record DynamicImportCheckRequest(IReadOnlyList<Guid> Documents, IReadOnlyList<string>? KeyProperties = null, IReadOnlyList<DynamicImportChoice>? Choices = null);

/// <summary>The list value <paramref name="ValueId"/> stands for <paramref name="Text"/> in <paramref name="Property"/>, for this import.</summary>
public sealed record DynamicImportChoice(string Property, string Text, Guid ValueId);

/// <param name="Rows">One per extracted record, in the order of the documents.</param>
/// <param name="Unmatched">The texts of value list properties no value matched, once per property and text.</param>
public sealed record DynamicImportCheckDto(IReadOnlyList<DynamicImportRowDto> Rows, IReadOnlyList<DynamicUnmatchedValueDto> Unmatched, IReadOnlyList<DynamicImportDocumentStateDto> Documents);

/// <summary>An extracted record in the JSON form of a record's values (a list value as its id).</summary>
/// <param name="ExistingId">The record the key properties found; null: a new one.</param>
public sealed record DynamicImportRowDto(Guid DocumentId, int Index, IReadOnlyDictionary<string, JsonElement> Values, IReadOnlyList<DynamicProblemDto> Problems, Guid? ExistingId);

/// <param name="ValueList">The key of the list, for adding an alias or a value.</param>
public sealed record DynamicUnmatchedValueDto(string Property, string ValueList, string Text, int Count);

/// <summary>Where the extraction of a document stands; only finished ones give rows.</summary>
public sealed record DynamicImportDocumentStateDto(Guid DocumentId, string FileName, ExtractionStatus? Status, string? Error);

/// <summary>Saves the rows of <see cref="DynamicImportCheckRequest.Documents"/>; the documents go to <paramref name="FilesProperty"/> of every record of theirs.</summary>
public sealed record DynamicImportSaveRequest(
    IReadOnlyList<Guid> Documents,
    DynamicDuplicateStrategy Strategy = DynamicDuplicateStrategy.Skip,
    IReadOnlyList<string>? KeyProperties = null,
    IReadOnlyList<DynamicImportChoice>? Choices = null,
    string? FilesProperty = null);

/// <summary>What happens to an existing record the key properties found.</summary>
[JsonConverter(typeof(DynamicEnumConverter<DynamicDuplicateStrategy>))]
public enum DynamicDuplicateStrategy
{
    /// <summary>It stays as it is.</summary>
    Skip,

    /// <summary>Only its empty values are filled.</summary>
    FillEmpty,

    /// <summary>Its values are replaced, except those a person changed by hand since it was created (the audit trail tells).</summary>
    KeepManual,

    /// <summary>Its values are replaced by the extracted ones (empty extracted values keep the stored ones).</summary>
    Overwrite,
}

/// <param name="Records">The records created or changed.</param>
public sealed record DynamicImportResultDto(int Created, int Updated, int Skipped, IReadOnlyList<Guid> Records, IReadOnlyList<DynamicImportFailureDto> Failed);

public sealed record DynamicImportFailureDto(Guid DocumentId, int Index, string Message);

/// <summary>A picture of an earlier document that shows where a property's value stands; sent to the AI as an example.</summary>
public sealed record DynamicReferenceImageDto(Guid Id, string SchemaKey, Guid PropertyId, string FileName, string ContentType, ExtractionRegion? Region, string? Hint);

/// <summary>The region and hint of a reference picture.</summary>
public sealed record DynamicReferenceImageRequest(ExtractionRegion? Region, string? Hint);
