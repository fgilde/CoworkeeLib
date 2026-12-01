using Coworkee.Client.Blazor.Layout;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Client.Blazor.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MudBlazor.Extensions.Core.Enums;
using Microsoft.JSInterop;
using Nextended.Core.Extensions;

namespace Coworkee.Client.Blazor.Components;

public partial class CoworkeeNavMenu : IDisposable
{
    private static readonly TreeViewMode[] ToggleableViewModes = [TreeViewMode.Default, TreeViewMode.List, TreeViewMode.FlatList];
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(250);
    private CancellationTokenSource? _pending;
    private HashSet<NavigationEntry>? _entries;
    private NavigationEntry? _selected;
    private TreeViewMode _viewMode = TreeViewMode.Default;
    private IReadOnlyDictionary<string, string?>? _settings;

    [Inject] private IEnumerable<INavigationContributor> Contributors { get; set; } = null!;

    [Inject] private CoworkeePages Pages { get; set; } = null!;

    [Inject] private IOptions<NavigationMenuOptions> MenuOptions { get; set; } = null!;

    [Inject] private LayoutPreferences Preferences { get; set; } = null!;

    [Inject] private Theming.ThemeService ThemeService { get; set; } = null!;

    [Inject] private IEnumerable<INavigationTargetProvider> Targets { get; set; } = null!;

    [Inject] private Groups.GroupLineage Lineage { get; set; } = null!;

    [Inject] private ILogger<CoworkeeNavMenu> Logger { get; set; } = null!;

    [Inject] private IJSRuntime JS { get; set; } = null!;

    [Inject] private PermissionStore Permissions { get; set; } = null!;

    [Inject] private NavigationBadges Badges { get; set; } = null!;

    [Inject] private Features.FeatureStore Features { get; set; } = null!;

    [Inject] private Microsoft.AspNetCore.Authorization.IAuthorizationService Authorization { get; set; } = null!;

    [CascadingParameter] private Task<Microsoft.AspNetCore.Components.Authorization.AuthenticationState>? AuthenticationState { get; set; }

    [Inject] private NavigationManager Nav { get; set; } = null!;

    [Inject] private IServiceProvider Services { get; set; } = null!;

    [Inject] private Localization.CoworkeeLocalizer L { get; set; } = null!;

    /// <summary>The drawer shows icons only: the tree becomes a flat icon list and the tools hide.</summary>
    [Parameter] public bool Mini { get; set; }

    /// <summary>The theme's logo above the menu; off while the navigation's head shows the app's name.</summary>
    [Parameter] public bool ShowLogo { get; set; } = true;

    private TreeViewMode ViewMode => Mini ? TreeViewMode.FlatList : _viewMode;

    private Theming.CoworkeeTheme Theme => ThemeService.Theme;

    private bool SingleExpand => Preferences.SingleExpand ?? Theme.NavSingleExpand;

    private Dictionary<string, object> TreeParameters => new()
    {
        ["ExpandBehaviour"] = SingleExpand ? TreeViewExpandBehaviour.SingleExpand : TreeViewExpandBehaviour.Default,
        ["RenderHomeLink"] = false,
        ["BackLinkLabel"] = L["Back"],
    };

    protected override async Task OnInitializedAsync()
    {
        Preferences.Changed += Refresh;
        ThemeService.Changed += SettingsChanged;
        Permissions.Changed += Reload;
        Features.Changed += Reload;
        Nav.LocationChanged += LocationChanged;
        Badges.Changed += Refresh;
        Lineage.Changed += Reload;
        foreach (var provider in Targets)
        {
            provider.Changed += Reload;
        }

        await BuildAsync();
    }

    internal const string FilterInput = ".cw-nav-filter input";

    public void Dispose()
    {
        Preferences.Changed -= Refresh;
        ThemeService.Changed -= SettingsChanged;
        Permissions.Changed -= Reload;
        Features.Changed -= Reload;
        Nav.LocationChanged -= LocationChanged;
        Badges.Changed -= Refresh;
        _pending?.Cancel();
        Lineage.Changed -= Reload;
        foreach (var provider in Targets)
        {
            provider.Changed -= Reload;
        }
    }

    private async Task BuildAsync()
    {
        var options = MenuOptions.Value;
        _settings = ThemeService.ClientSettings;
        var user = AuthenticationState is null ? new System.Security.Claims.ClaimsPrincipal() : (await AuthenticationState).User;
        var allowed = NavigationAccess.Linked(await NavigationAccess.AllowedAsync(Contributors.SelectMany(c => c.Items), user, Authorization, Features, Services), Pages, options);
        var (sections, arranged) = NavigationItems.Arrange(allowed, options, NavigationItems.Parse(_settings.GetValueOrDefault(Contracts.Settings.NavigationSettings.Items)));

        var shown = new List<NavEntry>();
        foreach (var entry in arranged.Where(e => !e.Hidden))
        {
            if (await VisibleFor.PassesAsync(entry.Rule, Permissions, Lineage))
            {
                shown.Add(entry);
            }
        }

        // own entries of a module (report:id): the provider's address, and only what the user may open (one call per kind)
        var resolved = new List<NavEntry>();
        var openable = new Dictionary<string, (INavigationTargetProvider Provider, IReadOnlySet<string> Ids)>(StringComparer.Ordinal);
        foreach (var kind in shown.Where(e => e.Target is not null).Select(e => Split(e.Target!)).Where(t => t.Id.Length > 0).GroupBy(t => t.Kind, StringComparer.Ordinal))
        {
            if (Targets.FirstOrDefault(p => p.Kind == kind.Key) is { } provider)
            {
                try
                {
                    openable[kind.Key] = (provider, await provider.OpenableAsync(kind.Select(t => t.Id).Distinct(StringComparer.Ordinal)));
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    // a failing module only loses its own entries
                    Logger.LogWarning(exception, "The {Kind} navigation entries did not load", kind.Key);
                }
            }
        }

        foreach (var entry in shown)
        {
            if (entry.Target is null)
            {
                resolved.Add(entry);
            }
            else if (Split(entry.Target) is var (kind, id) && openable.TryGetValue(kind, out var found) && found.Ids.Contains(id))
            {
                resolved.Add(entry with { Href = found.Provider.Href(id) });
            }
        }

        _entries = NavigationEntry.Build(sections, resolved, options.ShowHome ? options.HomeTitle : null);
        SelectCurrent();
    }

    private static (string Kind, string Id) Split(string target)
    {
        var cut = target.IndexOf(':');
        return cut < 0 ? (target, string.Empty) : (target[..cut], target[(cut + 1)..]);
    }

    private void SelectCurrent()
    {
        var path = "/" + Nav.ToBaseRelativePath(Nav.Uri).Split('?', '#')[0];
        _selected = _entries?.Recursive(e => e.Children ?? [])
            .Where(e => e.Href is { Length: > 0 } href && (href == "/" ? path == "/" : path.StartsWith(href, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(e => e.Href!.Length)
            .FirstOrDefault();
    }

    private static bool HasLink(NavigationEntry? entry) => !string.IsNullOrWhiteSpace(entry?.Href);

    private static bool Contains(NavigationEntry group, NavigationEntry? entry)
    {
        for (var parent = entry?.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent == group)
            {
                return true;
            }
        }

        return false;
    }

    private int GroupBadge(NavigationEntry group) => group.Children?.Sum(c => c.HasChildren ? GroupBadge(c) : Badges[c.Href]) ?? 0;

    // the tree reports the entry SelectCurrent chose as a selection too; going there would drop the query or leave a detail page
    private Task SelectAsync(NavigationEntry? entry)
    {
        if (HasLink(entry) && entry!.NewTab)
        {
            return JS.InvokeVoidAsync("open", entry.Href, "_blank").AsTask();
        }

        if (HasLink(entry) && entry != _selected)
        {
            _selected = entry;
            Nav.NavigateTo(entry!.Href!, entry.ForceLoad);
        }

        return Task.CompletedTask;
    }

    private void SetViewMode(TreeViewMode mode)
    {
        if (!Mini)
        {
            _viewMode = mode;
        }
    }

    private void LocationChanged(object? sender, LocationChangedEventArgs e)
    {
        SelectCurrent();
        Refresh();
    }

    private void Refresh() => InvokeAsync(StateHasChanged);

    // reloaded client settings can switch links on and off (Visible, e.g. the assistant's); a theme preview only repaints
    private void SettingsChanged()
    {
        if (ReferenceEquals(_settings, ThemeService.ClientSettings))
        {
            Refresh();
        }
        else
        {
            Reload();
        }
    }

    // a burst of signals (reports shared, memberships saved) rebuilds once
    private void Reload() => InvokeAsync(async () =>
    {
        _pending?.Cancel();
        var pending = _pending = new CancellationTokenSource();
        try
        {
            await Task.Delay(Settle, pending.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        await BuildAsync();
        StateHasChanged();
    });
}
