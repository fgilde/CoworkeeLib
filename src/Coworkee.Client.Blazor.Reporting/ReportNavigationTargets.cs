using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Client.Blazor.Reporting.Api;
using Coworkee.Client.Blazor.Realtime;
using Coworkee.Contracts.Realtime;
using Coworkee.Contracts.Reporting;
using Microsoft.Extensions.Logging;

namespace Coworkee.Client.Blazor.Reporting;

/// <summary>Reports as navigation and header entries (<c>report:id</c>): the reports the signed-in user sees, opened on the reporting page.</summary>
public sealed class ReportNavigationTargets(IReportsApi api, ReportingOptions options, RealtimeClient realtime, CoworkeeLocalizer l, ILogger<ReportNavigationTargets> logger)
    : INavigationTargetProvider, IAsyncDisposable
{
    private Task? _subscribing;
    private IAsyncDisposable? _subscription;

    public string Kind => "report";

    public string Label => "Report";

    public string Icon => MudBlazor.Icons.Material.Outlined.Assessment;

    public event Action? Changed;

    public async Task<IReadOnlyList<NavigationTarget>> PickableAsync(CancellationToken ct = default) =>
        [.. (await ReportsAsync(ct)).Select(r => new NavigationTarget(r.Id.ToString(), r.Name, Access(r)))];

    public async Task<IReadOnlySet<string>> OpenableAsync(IEnumerable<string> ids, CancellationToken ct = default)
    {
        var wanted = ids.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return (await ReportsAsync(ct)).Select(r => r.Id.ToString()).Where(wanted.Contains).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public string Href(string id) => "/" + options.Path(id);

    public ValueTask DisposeAsync() => _subscription?.DisposeAsync() ?? ValueTask.CompletedTask;

    private async Task<IReadOnlyList<ReportSummaryDto>> ReportsAsync(CancellationToken ct)
    {
        _subscribing ??= SubscribeAsync();
        return await api.GetReportsAsync(ct);
    }

    private async Task SubscribeAsync()
    {
        await Task.Yield(); // so a failure resets the cache after it was set
        try
        {
            _subscription = await realtime.SubscribeAsync(RealtimeTopics.Type("Report"), _ =>
            {
                Changed?.Invoke();
                return Task.CompletedTask;
            });
        }
        catch (Exception exception)
        {
            _subscribing = null; // the next use tries again
            logger.LogWarning(exception, "The report navigation entries do not follow realtime signals");
        }
    }

    // the summary names only the kind of sharing, not the roles or groups
    private string Access(ReportSummaryDto report) => l[report.Visibility switch
    {
        ReportVisibility.Organisation => "Everyone",
        ReportVisibility.Roles => "Selected roles",
        ReportVisibility.Groups => "Selected groups",
        _ => "Only the owner",
    }];
}
