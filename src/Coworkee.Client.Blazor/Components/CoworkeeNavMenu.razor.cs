using Coworkee.Client.Blazor.Layout;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Client.Blazor.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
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
    private int _version;
    private HashSet<NavigationEntry>? _entries;
    private MudBlazor.Extensions.Components.MudExTreeView<NavigationEntry>? _tree;
    private NavigationEntry? _selected;
    private TreeViewMode _viewMode = TreeViewMode.Default;
    private IReadOnlyDictionary<string, string?>? _settings;

    [Inject] private IOptions<NavigationMenuOptions> MenuOptions { get; set; } = null!;

    [Inject] private VisibleNavigation Visible { get; set; } = null!;

    [Inject] private CoworkeePages Pages { get; set; } = null!;

    [Inject] private Features.FeatureStore Features { get; set; } = null!;

    [Inject] private LayoutPreferences Preferences { get; set; } = null!;

    [Inject] private Theming.ThemeService ThemeService { get; set; } = null!;

    [Inject] private IEnumerable<INavigationTargetProvider> Targets { get; set; } = null!;

    [Inject] private Groups.GroupLineage Lineage { get; set; } = null!;

    [Inject] private IJSRuntime JS { get; set; } = null!;

    [Inject] private PermissionStore Permissions { get; set; } = null!;

    [Inject] private NavigationBadges Badges { get; set; } = null!;

    [CascadingParameter] private Task<Microsoft.AspNetCore.Components.Authorization.AuthenticationState>? AuthenticationState { get; set; }

    [Inject] private NavigationManager Nav { get; set; } = null!;

    [Inject] private Localization.CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private IServiceProvider Services { get; set; } = null!;

    private Coworkee.Client.Blazor.Ai.AssistantSurface? Surface => Services.GetService(typeof(Coworkee.Client.Blazor.Ai.AssistantSurface)) as Coworkee.Client.Blazor.Ai.AssistantSurface;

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
        if (Surface is { } surface)
        {
            surface.Revealing += RevealAsync;
        }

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
        if (Surface is { } surface)
        {
            surface.Revealing -= RevealAsync;
        }

        _pending?.Cancel();
        _pending?.Dispose();
        Lineage.Changed -= Reload;
        foreach (var provider in Targets)
        {
            provider.Changed -= Reload;
        }
    }

    private async Task BuildAsync()
    {
        // a slower build that started earlier must not overwrite a newer one
        var version = ++_version;
        // the settings the build reads (synchronously, before its first await)
        var settings = ThemeService.ClientSettings;
        var user = AuthenticationState is null ? new System.Security.Claims.ClaimsPrincipal() : (await AuthenticationState).User;
        var (sections, entries) = await Visible.BuildAsync(user);
        if (version != _version)
        {
            return;
        }

        _settings = settings;
        var options = MenuOptions.Value;
        _entries = NavigationEntry.Build(sections, entries, options.ShowHome ? options.HomeTitle : null, key => Pages.Href(NavigationItems.FrameHref(key)));
        SelectCurrent();
    }

    // an address with a query (the frame page's /view?entry=...) is the current one only with that query
    private void SelectCurrent()
    {
        var address = "/" + Nav.ToBaseRelativePath(Nav.Uri).Split('#')[0];
        var path = address.Split('?')[0];
        _selected = _entries?.Recursive(e => e.Children ?? [])
            .Where(e => e.Href is { Length: > 0 } href && (href == "/" ? path == "/"
                : href.Contains('?', StringComparison.Ordinal) ? address.Equals(href, StringComparison.OrdinalIgnoreCase) || address.StartsWith(href + "&", StringComparison.OrdinalIgnoreCase)
                : path.StartsWith(href, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(e => e.Href!.Length)
            .FirstOrDefault();
    }

    private static bool HasLink(NavigationEntry? entry) => !string.IsNullOrWhiteSpace(entry?.Href);

    private static bool Standalone(NavigationEntry? entry) => HasLink(entry) && entry!.OpenMode == Contracts.Settings.NavOpenMode.Standalone;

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
        if (Standalone(entry))
        {
            return JS.InvokeVoidAsync("open", NavigationItems.StandaloneHref(entry!.Href!, entry.ForceLoad), "_blank", "noopener,noreferrer").AsTask();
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

    // the assistant shows a menu entry or group: the groups above it open, the outermost first (single expand closes their siblings)
    // ponytail: the mini menu's group pop-ups stay closed; the spotlight then finds no visible entry and answers not_found
    private Task RevealAsync(string anchor) => InvokeAsync(() =>
    {
        var all = _entries?.Recursive(e => e.Children ?? []).ToList() ?? [];
        var entry = anchor.Split(':', 2) switch
        {
            ["nav", var href] => all.FirstOrDefault(e => e.Href == href),
            ["navgroup", var text] => all.FirstOrDefault(e => e.HasChildren && e.Text == text),
            _ => null,
        };
        if (entry is null || _tree is null)
        {
            return;
        }

        var parents = new List<NavigationEntry>();
        for (var parent = entry.Parent; parent is not null; parent = parent.Parent)
        {
            parents.Insert(0, parent);
        }

        foreach (var parent in parents)
        {
            _tree.SetExpanded(parent, true);
        }

        StateHasChanged();
    });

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
        var previous = _pending;
        previous?.Cancel();
        var pending = _pending = new CancellationTokenSource();
        previous?.Dispose();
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
