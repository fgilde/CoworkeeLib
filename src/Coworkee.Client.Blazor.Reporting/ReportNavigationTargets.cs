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
    private readonly List<IAsyncDisposable> _subscriptions = [];
    private bool _disposed;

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

    public async ValueTask DisposeAsync()
    {
        lock (_subscriptions)
        {
            _disposed = true;
        }

        await UnsubscribeAsync();
    }

    // the subscribing runs in the background: the list is taken under the lock, so a subscription added meanwhile is not lost or enumerated while it changes
    private async Task UnsubscribeAsync()
    {
        IAsyncDisposable[] subscriptions;
        lock (_subscriptions)
        {
            subscriptions = [.. _subscriptions];
            _subscriptions.Clear();
        }

        foreach (var subscription in subscriptions)
        {
            await subscription.DisposeAsync();
        }
    }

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
            // a report changed, or roles and groups did (the sharing to roles and groups reaches other users then)
            foreach (var topic in new[] { RealtimeTopics.Type("Report"), RealtimeTopics.TenantPermissions, RealtimeTopics.GlobalPermissions })
            {
                var subscription = await realtime.SubscribeAsync(topic, _ =>
                {
                    Changed?.Invoke();
                    return Task.CompletedTask;
                });
                lock (_subscriptions)
                {
                    if (!_disposed)
                    {
                        _subscriptions.Add(subscription);
                        continue;
                    }
                }

                // disposed while subscribing
                await subscription.DisposeAsync();
                return;
            }
        }
        catch (Exception exception)
        {
            // the next use tries again, with every topic
            await UnsubscribeAsync();
            _subscribing = null;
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
