using Coworkee.Client.Blazor.Api;
using Coworkee.Contracts.ExternalApis;

namespace Coworkee.Client.Blazor.ExternalApis.Api;

public interface IExternalApisApi
{
    Task<IReadOnlyList<ExternalApiConnectionDto>> GetConnectionsAsync(CancellationToken cancellationToken = default);

    Task<ExternalApiConnectionDto> SaveConnectionAsync(Guid? id, ExternalApiConnectionRequest request, CancellationToken cancellationToken = default);

    Task DeleteConnectionAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ExternalApiOperationDto>> GetOperationsAsync(CancellationToken cancellationToken = default);

    Task<ExternalApiOperationDto> SaveOperationAsync(Guid? id, ExternalApiOperationRequest request, CancellationToken cancellationToken = default);

    Task DeleteOperationAsync(Guid id, CancellationToken cancellationToken = default);

    Task<ExternalApiImportResultDto> ImportAsync(ExternalApiImportRequest request, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ExternalApiBindingDto>> GetBindingsAsync(CancellationToken cancellationToken = default);

    Task<ExternalApiBindingDto> SaveBindingAsync(Guid? id, ExternalApiBindingRequest request, CancellationToken cancellationToken = default);

    Task DeleteBindingAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ExternalApiOfferDto>> GetOffersAsync(string entitySet, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ExternalApiJobDto>> SendAsync(Guid bindingId, IReadOnlyList<Guid> ids, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ExternalApiJobDto>> GetJobsAsync(string? entitySet = null, Guid? recordId = null, int take = 50, CancellationToken cancellationToken = default);

    Task<ExternalApiJobDetailDto> GetJobAsync(Guid id, CancellationToken cancellationToken = default);

    Task<ExternalApiJobDto> RetryAsync(Guid id, CancellationToken cancellationToken = default);

    Task<string> ExplainAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ExternalApiJobDto>> FollowUpAsync(Guid id, Guid operationId, CancellationToken cancellationToken = default);
}

internal sealed class ExternalApisApi(HttpClient http) : ApiClientBase(http), IExternalApisApi
{
    private const string Base = "api/v1/external-apis";

    public async Task<IReadOnlyList<ExternalApiConnectionDto>> GetConnectionsAsync(CancellationToken cancellationToken = default) =>
        await GetAsync<ExternalApiConnectionDto[]>($"{Base}/connections", cancellationToken);

    public Task<ExternalApiConnectionDto> SaveConnectionAsync(Guid? id, ExternalApiConnectionRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<ExternalApiConnectionDto>(id is null ? HttpMethod.Post : HttpMethod.Put, $"{Base}/connections{Id(id)}", request, cancellationToken);

    public Task DeleteConnectionAsync(Guid id, CancellationToken cancellationToken = default) => SendAsync(HttpMethod.Delete, $"{Base}/connections/{id}", null, cancellationToken);

    public async Task<IReadOnlyList<ExternalApiOperationDto>> GetOperationsAsync(CancellationToken cancellationToken = default) =>
        await GetAsync<ExternalApiOperationDto[]>($"{Base}/operations", cancellationToken);

    public Task<ExternalApiOperationDto> SaveOperationAsync(Guid? id, ExternalApiOperationRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<ExternalApiOperationDto>(id is null ? HttpMethod.Post : HttpMethod.Put, $"{Base}/operations{Id(id)}", request, cancellationToken);

    public Task DeleteOperationAsync(Guid id, CancellationToken cancellationToken = default) => SendAsync(HttpMethod.Delete, $"{Base}/operations/{id}", null, cancellationToken);

    public Task<ExternalApiImportResultDto> ImportAsync(ExternalApiImportRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<ExternalApiImportResultDto>(HttpMethod.Post, $"{Base}/operations/import", request, cancellationToken);

    public async Task<IReadOnlyList<ExternalApiBindingDto>> GetBindingsAsync(CancellationToken cancellationToken = default) =>
        await GetAsync<ExternalApiBindingDto[]>($"{Base}/bindings", cancellationToken);

    public Task<ExternalApiBindingDto> SaveBindingAsync(Guid? id, ExternalApiBindingRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<ExternalApiBindingDto>(id is null ? HttpMethod.Post : HttpMethod.Put, $"{Base}/bindings{Id(id)}", request, cancellationToken);

    public Task DeleteBindingAsync(Guid id, CancellationToken cancellationToken = default) => SendAsync(HttpMethod.Delete, $"{Base}/bindings/{id}", null, cancellationToken);

    public async Task<IReadOnlyList<ExternalApiOfferDto>> GetOffersAsync(string entitySet, CancellationToken cancellationToken = default) =>
        await GetAsync<ExternalApiOfferDto[]>($"{Base}/offers/{Uri.EscapeDataString(entitySet)}", cancellationToken);

    public async Task<IReadOnlyList<ExternalApiJobDto>> SendAsync(Guid bindingId, IReadOnlyList<Guid> ids, CancellationToken cancellationToken = default) =>
        await SendAsync<ExternalApiJobDto[]>(HttpMethod.Post, $"{Base}/bindings/{bindingId}/send", ids, cancellationToken);

    public async Task<IReadOnlyList<ExternalApiJobDto>> GetJobsAsync(string? entitySet = null, Guid? recordId = null, int take = 50, CancellationToken cancellationToken = default) =>
        await GetAsync<ExternalApiJobDto[]>(
            $"{Base}/jobs?take={take}{(entitySet is null ? "" : $"&entitySet={Uri.EscapeDataString(entitySet)}")}{(recordId is null ? "" : $"&recordId={recordId}")}", cancellationToken);

    public Task<ExternalApiJobDetailDto> GetJobAsync(Guid id, CancellationToken cancellationToken = default) => GetAsync<ExternalApiJobDetailDto>($"{Base}/jobs/{id}", cancellationToken);

    public Task<ExternalApiJobDto> RetryAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendAsync<ExternalApiJobDto>(HttpMethod.Post, $"{Base}/jobs/{id}/retry", null, cancellationToken);

    public Task<string> ExplainAsync(Guid id, CancellationToken cancellationToken = default) => SendAsync<string>(HttpMethod.Post, $"{Base}/jobs/{id}/explain", null, cancellationToken);

    public async Task<IReadOnlyList<ExternalApiJobDto>> FollowUpAsync(Guid id, Guid operationId, CancellationToken cancellationToken = default) =>
        await SendAsync<ExternalApiJobDto[]>(HttpMethod.Post, $"{Base}/jobs/{id}/follow-up/{operationId}", null, cancellationToken);

    private static string Id(Guid? id) => id is null ? "" : $"/{id}";
}
