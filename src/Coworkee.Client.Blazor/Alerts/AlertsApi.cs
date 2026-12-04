using Coworkee.Client.Blazor.Api;
using Coworkee.Contracts.Alerts;
using Coworkee.Contracts.DataFilters;

namespace Coworkee.Client.Blazor.Alerts;

internal sealed class AlertsApi(HttpClient http) : ApiClientBase(http), IAlertsApi
{
    private const string Root = "api/v1/alerts";

    public async Task<IReadOnlyList<AlertRuleDto>> GetRulesAsync(CancellationToken cancellationToken = default) => await GetAsync<AlertRuleDto[]>($"{Root}/rules", cancellationToken);

    public async Task<IReadOnlyList<string>> GetSetsAsync(CancellationToken cancellationToken = default) => await GetAsync<string[]>($"{Root}/sets", cancellationToken);

    public async Task<IReadOnlyList<DataFilterFieldDto>> GetFieldsAsync(string entitySet, IReadOnlyCollection<string>? paths = null, CancellationToken cancellationToken = default) =>
        await GetAsync<DataFilterFieldDto[]>(
            $"{Root}/fields/{Uri.EscapeDataString(entitySet)}" + (paths is { Count: > 0 } ? "?" + string.Join('&', paths.Select(p => "path=" + Uri.EscapeDataString(p))) : string.Empty),
            cancellationToken);

    public Task<AlertPreviewDto> PreviewAsync(AlertRuleRequest rule, CancellationToken cancellationToken = default) =>
        SendAsync<AlertPreviewDto>(HttpMethod.Post, $"{Root}/preview", rule, cancellationToken);

    public Task<Guid> CreateAsync(AlertRuleRequest rule, CancellationToken cancellationToken = default) => SendAsync<Guid>(HttpMethod.Post, $"{Root}/rules", rule, cancellationToken);

    public Task UpdateAsync(Guid id, AlertRuleRequest rule, CancellationToken cancellationToken = default) => SendAsync(HttpMethod.Put, $"{Root}/rules/{id}", rule, cancellationToken);

    public Task DeleteAsync(Guid id, CancellationToken cancellationToken = default) => SendAsync(HttpMethod.Delete, $"{Root}/rules/{id}", null, cancellationToken);

    public Task RunAsync(Guid id, CancellationToken cancellationToken = default) => SendAsync(HttpMethod.Post, $"{Root}/rules/{id}/run", null, cancellationToken);

    public async Task<IReadOnlyList<AlertOccurrenceDto>> GetOccurrencesAsync(bool open = true, Guid? ruleId = null, int take = 200, CancellationToken cancellationToken = default) =>
        await GetAsync<AlertOccurrenceDto[]>($"{Root}/occurrences?open={(open ? "true" : "false")}&take={take}" + (ruleId is { } id ? $"&ruleId={id}" : string.Empty), cancellationToken);

    public Task<int> AcknowledgeAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken = default) =>
        SendAsync<int>(HttpMethod.Post, $"{Root}/occurrences/acknowledge", new AcknowledgeAlertsRequest(ids), cancellationToken);
}
