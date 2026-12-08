namespace Coworkee.Contracts.Data;

/// <summary>An entity set rows can be imported into. <see cref="KeyFields"/> find existing rows for update and upsert.</summary>
/// <param name="DocumentExtensions">Documents the import reads besides CSV, Excel and JSON (PDFs, pictures: their data is extracted with AI); empty without document extraction.</param>
public sealed record ImportTargetDto(string EntitySet, IReadOnlyList<ImportFieldDto> Fields, bool CanUpdate, bool CanUndo, IReadOnlyList<string> KeyFields, IReadOnlyList<string>? DocumentExtensions = null);
