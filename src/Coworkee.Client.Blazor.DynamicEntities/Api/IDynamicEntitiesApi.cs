using Coworkee.Contracts.DynamicEntities;

namespace Coworkee.Client.Blazor.DynamicEntities.Api;

/// <summary>
/// The dynamic entities of the server: the descriptions every signed-in user gets, the records of a set (their list is the OData set) and the
/// schema administration (needs <see cref="DynamicEntitiesPermissions.Schemas.Manage"/>). A refused call is an <see cref="Coworkee.Client.Blazor.Api.ApiException"/>.
/// </summary>
public interface IDynamicEntitiesApi
{
    /// <summary>Answered 409 when the server's schemas changed under the request: load the descriptions again, then ask again.</summary>
    const string SchemaChanged = "dynamic.schema_changed";

    /// <summary>The published schemas whose records the user may see, without the properties they may not read.</summary>
    Task<IReadOnlyList<DynamicSchemaDescriptionDto>> GetDescriptionsAsync(CancellationToken cancellationToken = default);

    /// <param name="set">The entity set or the key of the schema, here and below.</param>
    Task<DynamicRecordDto> GetRecordAsync(string set, Guid id, CancellationToken cancellationToken = default);

    /// <summary>A new record on the current version; the answer is the stored record with its warnings.</summary>
    Task<DynamicRecordDto> CreateRecordAsync(string set, DynamicRecordRequest request, CancellationToken cancellationToken = default);

    /// <summary>Changes the named values. With <paramref name="concurrencyToken"/> a record changed since is refused (409 <c>concurrency.conflict</c>).</summary>
    Task<DynamicRecordDto> UpdateRecordAsync(string set, Guid id, DynamicRecordRequest request, uint? concurrencyToken = null, CancellationToken cancellationToken = default);

    Task DeleteRecordAsync(string set, Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// The records a reference to <paramref name="target"/> (the key of a schema, else an entity set) can name, each with the text that stands for
    /// it: those of <paramref name="ids"/>, else the first that contain <paramref name="search"/>. Empty for a set the user may not see.
    /// </summary>
    Task<IReadOnlyList<ReferenceTitleDto>> LookupAsync(string target, IReadOnlyCollection<Guid>? ids = null, string? search = null, int? top = null, CancellationToken cancellationToken = default);

    /// <summary>Who refers to the record: per set and reference property the number of records the user sees, those that belong to it and plain references.</summary>
    Task<IReadOnlyList<RelatedSetDto>> GetRelatedAsync(string set, Guid id, CancellationToken cancellationToken = default);

    /// <summary>What raising the record to <paramref name="toVersion"/> (null: the current version) changes and what that version refuses of it.</summary>
    Task<RaisePreviewDto> PreviewRaiseAsync(string set, Guid id, int? toVersion = null, CancellationToken cancellationToken = default);

    /// <summary>Raises the record and what belongs to it in a job; the answer is the job's key for <see cref="GetJobAsync"/>.</summary>
    Task<Guid> RaiseAsync(string set, Guid id, int? toVersion = null, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DynamicSchemaDto>> GetSchemasAsync(CancellationToken cancellationToken = default);

    /// <summary>A schema with its versions and the columns of its table.</summary>
    Task<DynamicSchemaDetailDto> GetSchemaAsync(string key, CancellationToken cancellationToken = default);

    Task<DynamicSchemaDto> CreateSchemaAsync(SchemaRequest request, CancellationToken cancellationToken = default);

    /// <summary>Here and below: with <paramref name="concurrencyToken"/> a schema changed since is refused (409 <c>concurrency.conflict</c>).</summary>
    Task<DynamicSchemaDto> UpdateSchemaAsync(string key, SchemaRequest request, uint? concurrencyToken = null, CancellationToken cancellationToken = default);

    /// <summary>Saves the draft; a change that needs no new version applies at once (the answer has no draft then).</summary>
    Task<DynamicSchemaDto> SaveDraftAsync(string key, DynamicSchemaDefinition draft, uint? concurrencyToken = null, CancellationToken cancellationToken = default);

    Task<DynamicSchemaDto> DiscardDraftAsync(string key, uint? concurrencyToken = null, CancellationToken cancellationToken = default);

    Task<PublishPreviewDto> PreviewPublishAsync(string key, CancellationToken cancellationToken = default);

    Task<DynamicSchemaVersionDto> PublishAsync(string key, PublishSchemaRequest request, uint? concurrencyToken = null, CancellationToken cancellationToken = default);

    Task<DynamicSchemaDto> ArchiveAsync(string key, uint? concurrencyToken = null, CancellationToken cancellationToken = default);

    Task<DynamicSchemaDto> RestoreAsync(string key, uint? concurrencyToken = null, CancellationToken cancellationToken = default);

    /// <summary>What deleting the archived schema for good takes along (of every tenant) and what keeps it.</summary>
    Task<DynamicSchemaDeletionDto> GetDeletionAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>Deletes the archived schema for good in a job; <paramref name="confirm"/> is the key typed again. The answer is the key of the job.</summary>
    Task<Guid> DeleteSchemaAsync(string key, string confirm, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<UnusedColumnDto>> GetUnusedColumnsAsync(string key, CancellationToken cancellationToken = default);

    Task RemoveColumnsAsync(string key, RemoveColumnsRequest request, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DynamicSchemaJobDto>> GetJobsAsync(string? key = null, CancellationToken cancellationToken = default);

    /// <summary>A job the user started, or any job of the tenant for who manages the schemas.</summary>
    Task<DynamicSchemaJobDto> GetJobAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// What the formulas and time series of a record give with the values of the edit dialog, before it is saved: computed as the save computes them
    /// (same data, same permissions).
    /// </summary>
    Task<DynamicComputeDto> ComputeAsync(string set, DynamicComputeRequest request, CancellationToken cancellationToken = default);

    /// <summary>Computes the formulas of every record of the schema again in a job; the answer is the job's key.</summary>
    Task<Guid> RecomputeAsync(string key, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DynamicValueListDto>> GetValueListsAsync(CancellationToken cancellationToken = default);

    Task<DynamicValueListDto> CreateValueListAsync(ValueListRequest request, CancellationToken cancellationToken = default);

    Task<DynamicValueListDto> UpdateValueListAsync(string key, ValueListRequest request, uint? concurrencyToken = null, CancellationToken cancellationToken = default);

    /// <summary>Refused (409 <c>dynamic.in_use</c>) while a schema names the list.</summary>
    Task DeleteValueListAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>The values of a list with their attributes.</summary>
    Task<IReadOnlyList<DynamicListValueDto>> GetListValuesAsync(string key, CancellationToken cancellationToken = default);

    Task<DynamicListValueDto> CreateListValueAsync(string key, ListValueRequest request, CancellationToken cancellationToken = default);

    Task<DynamicListValueDto> UpdateListValueAsync(string key, Guid id, ListValueRequest request, uint? concurrencyToken = null, CancellationToken cancellationToken = default);

    Task DeleteListValueAsync(string key, Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DynamicConstantDto>> GetConstantsAsync(CancellationToken cancellationToken = default);

    Task<DynamicConstantDto> CreateConstantAsync(ConstantRequest request, CancellationToken cancellationToken = default);

    Task<DynamicConstantDto> UpdateConstantAsync(Guid id, ConstantRequest request, uint? concurrencyToken = null, CancellationToken cancellationToken = default);

    Task DeleteConstantAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>The mappings whose source the user may read (of <paramref name="sourceSet"/> only, if given); rules only with Mappings.Manage.</summary>
    Task<IReadOnlyList<DynamicMappingDto>> GetMappingsAsync(string? sourceSet = null, CancellationToken cancellationToken = default);

    Task<DynamicMappingFieldsDto> GetMappingFieldsAsync(string sourceSet, string targetSet, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DynamicMappedRecordDto>> PreviewMappingAsync(DynamicMappingPreviewRequest request, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Contracts.Data.MappingRule>> SuggestMappingAsync(DynamicMappingSuggestRequest request, CancellationToken cancellationToken = default);

    Task<DynamicMappingDto> CreateMappingAsync(DynamicMappingRequest request, CancellationToken cancellationToken = default);

    Task<DynamicMappingDto> UpdateMappingAsync(Guid id, DynamicMappingRequest request, uint? concurrencyToken = null, CancellationToken cancellationToken = default);

    Task DeleteMappingAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Records of the source as the target would get them (none chosen: the first ones the user sees); nothing is written.</summary>
    Task<DynamicMappingViewDto> ViewMappingAsync(Guid id, IReadOnlyList<Guid>? ids = null, CancellationToken cancellationToken = default);

    /// <summary>Creates target records through the import of the target (none chosen: every record the user sees, up to the limit); the answer is the job.</summary>
    Task<Contracts.Data.DataTransferJobDto> TransferMappingAsync(Guid id, IReadOnlyList<Guid>? ids = null, CancellationToken cancellationToken = default);

    Task<DynamicSchemaExport> ExportAsync(IReadOnlyList<string> keys, CancellationToken cancellationToken = default);

    /// <param name="json">The file of an export, as it is.</param>
    Task<IReadOnlyList<DynamicSchemaImportResult>> ImportAsync(string json, CancellationToken cancellationToken = default);

    /// <summary>The documents of the user waiting for the import of the set from documents.</summary>
    Task<IReadOnlyList<DynamicImportDocumentDto>> GetImportDocumentsAsync(string set, CancellationToken cancellationToken = default);

    /// <summary>Uploads a document and starts its extraction; <paramref name="ownerId"/>: the record the imported ones belong to.</summary>
    Task<DynamicImportDocumentDto> UploadImportDocumentAsync(string set, string fileName, string contentType, Stream content, Guid? ownerId = null, CancellationToken cancellationToken = default);

    Task DiscardImportDocumentAsync(string set, Guid id, CancellationToken cancellationToken = default);

    /// <summary>What saving the extracted records would do: list values matched, unmatched texts, existing records.</summary>
    Task<DynamicImportCheckDto> CheckImportAsync(string set, DynamicImportCheckRequest request, CancellationToken cancellationToken = default);

    Task<DynamicImportResultDto> SaveImportAsync(string set, DynamicImportSaveRequest request, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DynamicReferenceImageDto>> GetReferenceImagesAsync(string key, CancellationToken cancellationToken = default);

    Task<DynamicReferenceImageDto> AddReferenceImageAsync(string key, Guid propertyId, string fileName, string contentType, Stream content, CancellationToken cancellationToken = default);

    Task<DynamicReferenceImageDto> UpdateReferenceImageAsync(Guid id, DynamicReferenceImageRequest request, CancellationToken cancellationToken = default);

    Task DeleteReferenceImageAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>The address of a reference picture's content, relative to the API.</summary>
    string ReferenceImageUrl(Guid id);
}
