using Coworkee.Client.Blazor.Cms.Api;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Client.Blazor.Realtime;
using Coworkee.Contracts.Cms;
using Coworkee.Contracts.Realtime;
using Coworkee.Contracts.Settings;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Logging;

namespace Coworkee.Client.Blazor.Cms;

/// <summary>
/// Pages as navigation and header entries (<c>page:id</c>): the pages the current user may open, at <c>/{BasePath}/{slug}</c>. <see cref="Changed"/>
/// also drives the footer (<see cref="CmsFooterContributor"/>) and an open page (<see cref="Pages.CmsPageView"/>).
/// </summary>
public sealed class CmsNavigationTargets(
    ICmsApi api, CmsOptions options, RealtimeClient realtime, AuthenticationStateProvider authentication, CoworkeeLocalizer l, ILogger<CmsNavigationTargets> logger)
    : INavigationTargetProvider, IAsyncDisposable
{
    private Task? _subscribing;
    // set by a failed subscribe before it logs: the next use tries again (a reset of _subscribing could come before ??= stores the task)
    private volatile bool _failed;
    private readonly List<IAsyncDisposable> _subscriptions = [];
    private bool _disposed;

    // the pages loaded last: Href and OpenMode get only the id, and are asked after OpenableAsync
    private IReadOnlyDictionary<string, CmsVisiblePageDto> _pages = new Dictionary<string, CmsVisiblePageDto>();

    public string Kind => "page";

    public string Label => "Page";

    public string Icon => MudBlazor.Icons.Material.Outlined.Article;

    public event Action? Changed;

    public async Task<IReadOnlyList<NavigationTarget>> PickableAsync(CancellationToken ct = default) =>
        [.. (await VisibleAsync(ct)).Select(p => new NavigationTarget(p.Id.ToString(), p.Title, Access(p.Access)))];

    public async Task<IReadOnlySet<string>> OpenableAsync(IEnumerable<string> ids, CancellationToken ct = default)
    {
        var wanted = ids.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return (await VisibleAsync(ct)).Select(p => p.Id.ToString()).Where(wanted.Contains).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public string Href(string id) => "/" + options.Path(_pages.GetValueOrDefault(id)?.Slug);

    /// <summary>A page without the app's layout opens in a new tab; it follows the page's setting (a saved page raises <see cref="Changed"/>).</summary>
    public NavOpenMode OpenMode(string id) => _pages.GetValueOrDefault(id) is { WithLayout: false } ? NavOpenMode.Standalone : NavOpenMode.InLayout;

    /// <summary>The address of a page.</summary>
    public string Href(CmsVisiblePageDto page) => "/" + options.Path(page.Slug);

    /// <summary>The pages the current user may open; follows the realtime signals from the first call on.</summary>
    public async Task<IReadOnlyList<CmsVisiblePageDto>> VisibleAsync(CancellationToken ct = default)
    {
        Follow();
        var pages = await api.GetVisiblePagesAsync(ct);
        _pages = pages.ToDictionary(p => p.Id.ToString(), StringComparer.OrdinalIgnoreCase);
        return pages;
    }

    /// <summary>Raises <see cref="Changed"/> from now on when a page or the roles and groups change (only for a signed-in user).</summary>
    public void Follow()
    {
        if (_subscribing is null || _failed)
        {
            _failed = false;
            _subscribing = SubscribeAsync();
        }
    }

    public ValueTask DisposeAsync()
    {
        // a subscribe still running disposes what it gets from now on
        _disposed = true;
        return UnsubscribeAsync();
    }

    private async ValueTask UnsubscribeAsync()
    {
        // a subscribe still running adds to the list meanwhile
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

    private async Task SubscribeAsync()
    {
        try
        {
            // the hub takes signed-in users only: a signed-out visitor sees changes on the next load (signing in loads the app anew)
            if ((await authentication.GetAuthenticationStateAsync()).User.Identity?.IsAuthenticated != true)
            {
                return;
            }

            // a page changed, or roles and groups did (pages for roles and groups reach other users then)
            foreach (var topic in new[] { CmsTopics.Changed, RealtimeTopics.TenantPermissions, RealtimeTopics.GlobalPermissions })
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

                await subscription.DisposeAsync();
                return;
            }
        }
        catch (Exception exception)
        {
            // the next use tries again, with every topic
            await UnsubscribeAsync();
            _failed = true;
            logger.LogWarning(exception, "The pages do not follow realtime signals");
        }
    }

    private string Access(CmsAccess access) => l[AccessText(access)];

    /// <summary>The text key that names who may open a page (also in the admin list and editor).</summary>
    internal static string AccessText(CmsAccess access) => access switch
    {
        CmsAccess.Anonymous => "Everyone, also signed out",
        CmsAccess.SignedIn => "Everyone signed in",
        CmsAccess.Roles => "Selected roles",
        _ => "Selected groups",
    };
}
