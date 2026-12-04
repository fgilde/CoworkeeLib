using Coworkee.Contracts.Workflows;

namespace Coworkee.Client.Blazor.Workflows;

/// <summary>The Elsa workflow definitions of the workflows page (Coworkee.Workflows.Elsa).</summary>
public interface IElsaWorkflowsApi
{
    Task<ElsaWorkflowListDto> GetAsync(CancellationToken cancellationToken = default);

    /// <summary>Switches a definition on (publishes its latest version) or off (retracts it).</summary>
    Task<ElsaWorkflowDto> SwitchAsync(string definitionId, bool enabled, CancellationToken cancellationToken = default);
}

internal sealed class ElsaWorkflowsApi(HttpClient http) : Api.ApiClientBase(http), IElsaWorkflowsApi
{
    public Task<ElsaWorkflowListDto> GetAsync(CancellationToken cancellationToken = default) =>
        GetAsync<ElsaWorkflowListDto>("api/v1/workflows/elsa/definitions", cancellationToken);

    public Task<ElsaWorkflowDto> SwitchAsync(string definitionId, bool enabled, CancellationToken cancellationToken = default) =>
        SendAsync<ElsaWorkflowDto>(HttpMethod.Put, $"api/v1/workflows/elsa/definitions/{Uri.EscapeDataString(definitionId)}/enabled", new ElsaWorkflowSwitchRequest(enabled), cancellationToken);
}
