using System.Net.Http.Json;
using System.Text;
using Coworkee.Client.Blazor.Api;
using Coworkee.Contracts;
using Coworkee.Contracts.DynamicEntities;

namespace Coworkee.Client.Blazor.DynamicEntities.Api;

internal sealed class DynamicEntitiesApi(HttpClient http) : ApiClientBase(http), IDynamicEntitiesApi
{
    private const string Records = "api/v1/dynamic";
    private const string Schemas = "api/v1/dynamic-schemas";
    private const string Lists = "api/v1/dynamic-value-lists";
    private const string Constants = "api/v1/dynamic-constants";
    private const string Mappings = "api/v1/dynamic-mappings";

    public async Task<IReadOnlyList<DynamicSchemaDescriptionDto>> GetDescriptionsAsync(CancellationToken cancellationToken = default) =>
        await GetAsync<DynamicSchemaDescriptionDto[]>($"{Records}/schemas", cancellationToken);

    public Task<DynamicRecordDto> GetRecordAsync(string set, Guid id, CancellationToken cancellationToken = default) =>
        GetAsync<DynamicRecordDto>($"{Records}/{Name(set)}/{id}", cancellationToken);

    public Task<DynamicRecordDto> CreateRecordAsync(string set, DynamicRecordRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<DynamicRecordDto>(HttpMethod.Post, $"{Records}/{Name(set)}", request, cancellationToken);

    public Task<DynamicRecordDto> UpdateRecordAsync(string set, Guid id, DynamicRecordRequest request, uint? concurrencyToken = null, CancellationToken cancellationToken = default) =>
        SendAsync<DynamicRecordDto>(HttpMethod.Put, $"{Records}/{Name(set)}/{id}{Token(concurrencyToken)}", request, cancellationToken);

    public Task DeleteRecordAsync(string set, Guid id, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Delete, $"{Records}/{Name(set)}/{id}", null, cancellationToken);

    public async Task<IReadOnlyList<ReferenceTitleDto>> LookupAsync(string target, IReadOnlyCollection<Guid>? ids = null, string? search = null, int? top = null, CancellationToken cancellationToken = default)
    {
        string[] query = [.. (ids ?? []).Select(id => $"ids={id}"), .. search is { Length: > 0 } ? [$"search={Name(search)}"] : Array.Empty<string>(), .. top is { } most ? [$"top={most}"] : Array.Empty<string>()];
        return await GetAsync<ReferenceTitleDto[]>($"{Records}/lookup/{Name(target)}{(query.Length == 0 ? null : "?" + string.Join('&', query))}", cancellationToken);
    }

    public async Task<IReadOnlyList<RelatedSetDto>> GetRelatedAsync(string set, Guid id, CancellationToken cancellationToken = default) =>
        await GetAsync<RelatedSetDto[]>($"{Records}/{Name(set)}/{id}/related", cancellationToken);

    public Task<RaisePreviewDto> PreviewRaiseAsync(string set, Guid id, int? toVersion = null, CancellationToken cancellationToken = default) =>
        GetAsync<RaisePreviewDto>($"{Records}/{Name(set)}/{id}/raise-preview{To(toVersion)}", cancellationToken);

    public Task<Guid> RaiseAsync(string set, Guid id, int? toVersion = null, CancellationToken cancellationToken = default) =>
        SendAsync<Guid>(HttpMethod.Post, $"{Records}/{Name(set)}/{id}/raise{To(toVersion)}", null, cancellationToken);

    public async Task<IReadOnlyList<DynamicSchemaDto>> GetSchemasAsync(CancellationToken cancellationToken = default) => await GetAsync<DynamicSchemaDto[]>(Schemas, cancellationToken);

    public Task<DynamicSchemaDetailDto> GetSchemaAsync(string key, CancellationToken cancellationToken = default) =>
        GetAsync<DynamicSchemaDetailDto>($"{Schemas}/{Name(key)}", cancellationToken);

    public Task<DynamicSchemaDto> CreateSchemaAsync(SchemaRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<DynamicSchemaDto>(HttpMethod.Post, Schemas, request, cancellationToken);

    public Task<DynamicSchemaDto> UpdateSchemaAsync(string key, SchemaRequest request, uint? concurrencyToken = null, CancellationToken cancellationToken = default) =>
        SendAsync<DynamicSchemaDto>(HttpMethod.Put, $"{Schemas}/{Name(key)}{Token(concurrencyToken)}", request, cancellationToken);

    // the definition in its own form (DynamicDefinitionJson), not the one of the API's options: what a newer library wrote stays in the text
    public async Task<DynamicSchemaDto> SaveDraftAsync(string key, DynamicSchemaDefinition draft, uint? concurrencyToken = null, CancellationToken cancellationToken = default)
    {
        using var content = new StringContent(DynamicDefinitionJson.Serialize(draft), Encoding.UTF8, "application/json");
        using var response = await SendContentAsync(HttpMethod.Put, $"{Schemas}/{Name(key)}/draft{Token(concurrencyToken)}", content, cancellationToken);
        return await ReadAsync<DynamicSchemaDto>(response, cancellationToken);
    }

    public Task<DynamicSchemaDto> DiscardDraftAsync(string key, uint? concurrencyToken = null, CancellationToken cancellationToken = default) =>
        SendAsync<DynamicSchemaDto>(HttpMethod.Delete, $"{Schemas}/{Name(key)}/draft{Token(concurrencyToken)}", null, cancellationToken);

    public Task<PublishPreviewDto> PreviewPublishAsync(string key, CancellationToken cancellationToken = default) =>
        GetAsync<PublishPreviewDto>($"{Schemas}/{Name(key)}/publish-preview", cancellationToken);

    public Task<DynamicSchemaVersionDto> PublishAsync(string key, PublishSchemaRequest request, uint? concurrencyToken = null, CancellationToken cancellationToken = default) =>
        SendAsync<DynamicSchemaVersionDto>(HttpMethod.Post, $"{Schemas}/{Name(key)}/publish{Token(concurrencyToken)}", request, cancellationToken);

    public Task<DynamicSchemaDto> ArchiveAsync(string key, uint? concurrencyToken = null, CancellationToken cancellationToken = default) =>
        SendAsync<DynamicSchemaDto>(HttpMethod.Post, $"{Schemas}/{Name(key)}/archive{Token(concurrencyToken)}", null, cancellationToken);

    public Task<DynamicSchemaDto> RestoreAsync(string key, uint? concurrencyToken = null, CancellationToken cancellationToken = default) =>
        SendAsync<DynamicSchemaDto>(HttpMethod.Post, $"{Schemas}/{Name(key)}/restore{Token(concurrencyToken)}", null, cancellationToken);

    public Task<DynamicSchemaDeletionDto> GetDeletionAsync(string key, CancellationToken cancellationToken = default) =>
        GetAsync<DynamicSchemaDeletionDto>($"{Schemas}/{Name(key)}/deletion", cancellationToken);

    public Task<Guid> DeleteSchemaAsync(string key, string confirm, CancellationToken cancellationToken = default) =>
        SendAsync<Guid>(HttpMethod.Delete, $"{Schemas}/{Name(key)}?confirm={Uri.EscapeDataString(confirm)}", null, cancellationToken);

    public async Task<IReadOnlyList<UnusedColumnDto>> GetUnusedColumnsAsync(string key, CancellationToken cancellationToken = default) =>
        await GetAsync<UnusedColumnDto[]>($"{Schemas}/{Name(key)}/unused-columns", cancellationToken);

    public Task RemoveColumnsAsync(string key, RemoveColumnsRequest request, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Post, $"{Schemas}/{Name(key)}/unused-columns", request, cancellationToken);

    public async Task<IReadOnlyList<DynamicSchemaJobDto>> GetJobsAsync(string? key = null, CancellationToken cancellationToken = default) =>
        await GetAsync<DynamicSchemaJobDto[]>($"{Schemas}/jobs{(key is null ? null : $"?key={Name(key)}")}", cancellationToken);

    public Task<DynamicSchemaJobDto> GetJobAsync(Guid id, CancellationToken cancellationToken = default) => GetAsync<DynamicSchemaJobDto>($"{Schemas}/jobs/{id}", cancellationToken);

    public Task<DynamicComputeDto> ComputeAsync(string set, DynamicComputeRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<DynamicComputeDto>(HttpMethod.Post, $"{Records}/{Name(set)}/compute", request, cancellationToken);

    public Task<Guid> RecomputeAsync(string key, CancellationToken cancellationToken = default) =>
        SendAsync<Guid>(HttpMethod.Post, $"{Schemas}/{Name(key)}/recompute", null, cancellationToken);

    public async Task<IReadOnlyList<DynamicValueListDto>> GetValueListsAsync(CancellationToken cancellationToken = default) =>
        await GetAsync<DynamicValueListDto[]>(Lists, cancellationToken);

    public Task<DynamicValueListDto> CreateValueListAsync(ValueListRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<DynamicValueListDto>(HttpMethod.Post, Lists, request, cancellationToken);

    public Task<DynamicValueListDto> UpdateValueListAsync(string key, ValueListRequest request, uint? concurrencyToken = null, CancellationToken cancellationToken = default) =>
        SendAsync<DynamicValueListDto>(HttpMethod.Put, $"{Lists}/{Name(key)}{Token(concurrencyToken)}", request, cancellationToken);

    public Task DeleteValueListAsync(string key, CancellationToken cancellationToken = default) => SendAsync(HttpMethod.Delete, $"{Lists}/{Name(key)}", null, cancellationToken);

    public async Task<IReadOnlyList<DynamicListValueDto>> GetListValuesAsync(string key, CancellationToken cancellationToken = default) =>
        await GetAsync<DynamicListValueDto[]>($"{Lists}/{Name(key)}/values", cancellationToken);

    public Task<DynamicListValueDto> CreateListValueAsync(string key, ListValueRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<DynamicListValueDto>(HttpMethod.Post, $"{Lists}/{Name(key)}/values", request, cancellationToken);

    public Task<DynamicListValueDto> UpdateListValueAsync(string key, Guid id, ListValueRequest request, uint? concurrencyToken = null, CancellationToken cancellationToken = default) =>
        SendAsync<DynamicListValueDto>(HttpMethod.Put, $"{Lists}/{Name(key)}/values/{id}{Token(concurrencyToken)}", request, cancellationToken);

    public Task DeleteListValueAsync(string key, Guid id, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Delete, $"{Lists}/{Name(key)}/values/{id}", null, cancellationToken);

    public async Task<IReadOnlyList<DynamicConstantDto>> GetConstantsAsync(CancellationToken cancellationToken = default) =>
        await GetAsync<DynamicConstantDto[]>(Constants, cancellationToken);

    public Task<DynamicConstantDto> CreateConstantAsync(ConstantRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<DynamicConstantDto>(HttpMethod.Post, Constants, request, cancellationToken);

    public Task<DynamicConstantDto> UpdateConstantAsync(Guid id, ConstantRequest request, uint? concurrencyToken = null, CancellationToken cancellationToken = default) =>
        SendAsync<DynamicConstantDto>(HttpMethod.Put, $"{Constants}/{id}{Token(concurrencyToken)}", request, cancellationToken);

    public Task DeleteConstantAsync(Guid id, CancellationToken cancellationToken = default) => SendAsync(HttpMethod.Delete, $"{Constants}/{id}", null, cancellationToken);

    public async Task<IReadOnlyList<DynamicMappingDto>> GetMappingsAsync(string? sourceSet = null, CancellationToken cancellationToken = default) =>
        await GetAsync<DynamicMappingDto[]>(sourceSet is null ? Mappings : $"{Mappings}?source={Name(sourceSet)}", cancellationToken);

    public Task<DynamicMappingFieldsDto> GetMappingFieldsAsync(string sourceSet, string targetSet, CancellationToken cancellationToken = default) =>
        GetAsync<DynamicMappingFieldsDto>($"{Mappings}/fields?source={Name(sourceSet)}&target={Name(targetSet)}", cancellationToken);

    public async Task<IReadOnlyList<DynamicMappedRecordDto>> PreviewMappingAsync(DynamicMappingPreviewRequest request, CancellationToken cancellationToken = default) =>
        await SendAsync<DynamicMappedRecordDto[]>(HttpMethod.Post, $"{Mappings}/preview", request, cancellationToken);

    public async Task<IReadOnlyList<Contracts.Data.MappingRule>> SuggestMappingAsync(DynamicMappingSuggestRequest request, CancellationToken cancellationToken = default) =>
        await SendAsync<Contracts.Data.MappingRule[]>(HttpMethod.Post, $"{Mappings}/suggest", request, cancellationToken);

    public Task<DynamicMappingDto> CreateMappingAsync(DynamicMappingRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<DynamicMappingDto>(HttpMethod.Post, Mappings, request, cancellationToken);

    public Task<DynamicMappingDto> UpdateMappingAsync(Guid id, DynamicMappingRequest request, uint? concurrencyToken = null, CancellationToken cancellationToken = default) =>
        SendAsync<DynamicMappingDto>(HttpMethod.Put, $"{Mappings}/{id}{Token(concurrencyToken)}", request, cancellationToken);

    public Task DeleteMappingAsync(Guid id, CancellationToken cancellationToken = default) => SendAsync(HttpMethod.Delete, $"{Mappings}/{id}", null, cancellationToken);

    public Task<DynamicMappingViewDto> ViewMappingAsync(Guid id, IReadOnlyList<Guid>? ids = null, CancellationToken cancellationToken = default) =>
        SendAsync<DynamicMappingViewDto>(HttpMethod.Post, $"{Mappings}/{id}/view", new DynamicMappingRecordsRequest(ids), cancellationToken);

    public Task<Contracts.Data.DataTransferJobDto> TransferMappingAsync(Guid id, IReadOnlyList<Guid>? ids = null, CancellationToken cancellationToken = default) =>
        SendAsync<Contracts.Data.DataTransferJobDto>(HttpMethod.Post, $"{Mappings}/{id}/transfer", new DynamicMappingRecordsRequest(ids), cancellationToken);

    public Task<DynamicSchemaExport> ExportAsync(IReadOnlyList<string> keys, CancellationToken cancellationToken = default) =>
        GetAsync<DynamicSchemaExport>($"{Schemas}/export?{string.Join('&', keys.Select(k => $"keys={Name(k)}"))}", cancellationToken);

    public async Task<IReadOnlyList<DynamicSchemaImportResult>> ImportAsync(string json, CancellationToken cancellationToken = default)
    {
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await SendContentAsync(HttpMethod.Post, $"{Schemas}/import", content, cancellationToken);
        return await ReadAsync<DynamicSchemaImportResult[]>(response, cancellationToken);
    }

    public async Task<IReadOnlyList<DynamicImportDocumentDto>> GetImportDocumentsAsync(string set, CancellationToken cancellationToken = default) =>
        await GetAsync<DynamicImportDocumentDto[]>($"{Records}/{Name(set)}/imports", cancellationToken);

    public async Task<DynamicImportDocumentDto> UploadImportDocumentAsync(string set, string fileName, string contentType, Stream content, Guid? ownerId = null, CancellationToken cancellationToken = default)
    {
        using var form = new MultipartFormDataContent { { File(content, contentType), "file", fileName } };
        using var response = await SendContentAsync(HttpMethod.Post, $"{Records}/{Name(set)}/imports{(ownerId is { } owner ? $"?ownerId={owner}" : null)}", form, cancellationToken);
        return await ReadAsync<DynamicImportDocumentDto>(response, cancellationToken);
    }

    public Task DiscardImportDocumentAsync(string set, Guid id, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Delete, $"{Records}/{Name(set)}/imports/{id}", null, cancellationToken);

    public Task<DynamicImportCheckDto> CheckImportAsync(string set, DynamicImportCheckRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<DynamicImportCheckDto>(HttpMethod.Post, $"{Records}/{Name(set)}/imports/check", request, cancellationToken);

    public Task<DynamicImportResultDto> SaveImportAsync(string set, DynamicImportSaveRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<DynamicImportResultDto>(HttpMethod.Post, $"{Records}/{Name(set)}/imports/save", request, cancellationToken);

    public async Task<IReadOnlyList<DynamicReferenceImageDto>> GetReferenceImagesAsync(string key, CancellationToken cancellationToken = default) =>
        await GetAsync<DynamicReferenceImageDto[]>($"{Schemas}/{Name(key)}/reference-images", cancellationToken);

    public async Task<DynamicReferenceImageDto> AddReferenceImageAsync(string key, Guid propertyId, string fileName, string contentType, Stream content, CancellationToken cancellationToken = default)
    {
        using var form = new MultipartFormDataContent { { File(content, contentType), "file", fileName } };
        using var response = await SendContentAsync(HttpMethod.Post, $"{Schemas}/{Name(key)}/reference-images?propertyId={propertyId}", form, cancellationToken);
        return await ReadAsync<DynamicReferenceImageDto>(response, cancellationToken);
    }

    public Task<DynamicReferenceImageDto> UpdateReferenceImageAsync(Guid id, DynamicReferenceImageRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<DynamicReferenceImageDto>(HttpMethod.Put, $"{Schemas}/reference-images/{id}", request, cancellationToken);

    public Task DeleteReferenceImageAsync(Guid id, CancellationToken cancellationToken = default) => SendAsync(HttpMethod.Delete, $"{Schemas}/reference-images/{id}", null, cancellationToken);

    public string ReferenceImageUrl(Guid id) => $"{Schemas}/reference-images/{id}/content";

    private static StreamContent File(Stream content, string contentType)
    {
        var file = new StreamContent(content);
        file.Headers.ContentType = System.Net.Http.Headers.MediaTypeHeaderValue.TryParse(contentType, out var type) ? type : new("application/octet-stream");
        return file;
    }

    // a name from the address bar never becomes another route
    private static string Name(string name) => Uri.EscapeDataString(name);

    private static string To(int? version) => version is null ? string.Empty : $"?toVersion={version}";

    private static string Token(uint? token) => token is null ? string.Empty : $"?concurrencyToken={token}";
}
