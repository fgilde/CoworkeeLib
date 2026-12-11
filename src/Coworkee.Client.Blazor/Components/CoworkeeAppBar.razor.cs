using Coworkee.Client.Blazor.Layout;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Client.Blazor.Security;
using Coworkee.Client.Blazor.Theming;
using Coworkee.Contracts.Ai;
using Coworkee.Contracts.Settings;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;
using MudBlazor;
using MudBlazor.Extensions;
using Microsoft.JSInterop;

namespace Coworkee.Client.Blazor.Components;

/// <summary>
/// One app bar in the order, places and visibility the administrator chose (<see cref="HeaderSettings.Items"/>), at its edge of the window
/// (<see cref="HeaderLayout"/>); the layout renders a second one with <see cref="Second"/>. Apps add items with <see cref="IAppBarContributor"/>.
/// </summary>
public partial class CoworkeeAppBar : IDisposable
{
    private IReadOnlyList<(HeaderItem Item, HeaderPlacement Placement)> _arranged = [];
    private HeaderLayout _layout = HeaderLayout.Default;
    private IReadOnlyList<HeaderItemSetting> _restricted = [];
    private IReadOnlySet<string> _permitted = new HashSet<string>();
    private IReadOnlyDictionary<string, string?>? _settings;
    private CoworkeeCommandPalette? _palette;
    private IReadOnlyDictionary<string, string> _hrefs = new Dictionary<string, string>();
    private CancellationTokenSource? _pending;
    private bool _disposed;

    [Inject] private IEnumerable<IAppBarContributor> Contributors { get; set; } = null!;

    [Inject] private LayoutPreferences Preferences { get; set; } = null!;

    [Inject] private ThemeService Themes { get; set; } = null!;

    [Inject] private CoworkeePages Links { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [Inject] private PermissionStore Permissions { get; set; } = null!;

    [Inject] private Groups.GroupLineage Lineage { get; set; } = null!;

    [Inject] private IEnumerable<INavigationTargetProvider> Targets { get; set; } = null!;

    [Inject] private ILogger<CoworkeeAppBar> Logger { get; set; } = null!;

    [Inject] private Localization.CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private NavigationManager Nav { get; set; } = null!;

    [Inject] private IJSRuntime JS { get; set; } = null!;

    [Inject] private VisibleNavigation Visible { get; set; } = null!;

    [Inject] private Microsoft.AspNetCore.Components.Authorization.AuthenticationStateProvider Authentication { get; set; } = null!;

    [Parameter] public bool Dark { get; set; }

    [Parameter] public EventCallback ToggleDrawer { get; set; }

    [Parameter] public EventCallback ToggleDark { get; set; }

    /// <summary>Phone width: one bar at the top, the secondary actions and the second bar's items sit in its overflow menu.</summary>
    [Parameter] public bool Compact { get; set; }

    /// <summary>The second app bar: the items placed there (<see cref="HeaderPlacement.SecondBar"/>, <see cref="HeaderPlacement.SecondOverflow"/>).</summary>
    [Parameter] public bool Second { get; set; }

    [Parameter] public HeaderPosition Position { get; set; } = HeaderPosition.Top;

    /// <summary>The menu button and the app's name at the start of the bar (a bar across the window only).</summary>
    [Parameter] public bool ShowBrand { get; set; } = true;

    /// <summary>The menu button with the name; off while the navigation carries its own.</summary>
    [Parameter] public bool ShowMenuButton { get; set; } = true;

    private string TestId => Second ? "app-bar-2" : "app-bar";

    private Task ToggleRightToLeftAsync() => Preferences.SetRightToLeftAsync(!Preferences.RightToLeft);

    private IReadOnlyList<HeaderItem> Bar => Placed(Second ? HeaderPlacement.SecondBar : HeaderPlacement.Bar);

    private IReadOnlyList<HeaderItem> Overflow => Placed(Second ? HeaderPlacement.SecondOverflow : HeaderPlacement.Overflow);

    private bool HasSpacer => Bar.Any(i => HeaderItems.IsSpacer(i.Id));

    // each item with the end of the bar it sits at: after a spacer the far end; without one the end across the window, the top at the side
    private List<(HeaderItem Item, bool End)> Laid(bool vertical)
    {
        var end = !vertical && !HasSpacer;
        var laid = new List<(HeaderItem, bool)>();
        foreach (var item in Bar)
        {
            end |= HeaderItems.IsSpacer(item.Id);
            laid.Add((item, end));
        }

        return laid;
    }

    // the hidden palette keeps Ctrl+K and opens from the overflow menu: in the bar whose overflow menu has the search, in the first one when it is hidden
    private bool HasHiddenPalette => _arranged.FirstOrDefault(a => a.Item.Id == HeaderItems.Search) is { Item: not null } search
        && (Where(search) == (Second ? HeaderPlacement.SecondOverflow : HeaderPlacement.Overflow) || (!Second && Where(search) == HeaderPlacement.Hidden));

    private bool HasPalette => HasHiddenPalette || Bar.Any(i => i.Id == HeaderItems.Search);

    private IReadOnlyList<HeaderItem> Placed(HeaderPlacement placement) =>
        _arranged.Where(a => Where(a) == placement && Shown(a.Item)).Select(a => a.Item).ToList();

    private HeaderPlacement Where((HeaderItem Item, HeaderPlacement Placement) entry)
    {
        var placement = _layout.Effective(entry.Placement);
        if (!Compact)
        {
            return placement;
        }

        return placement switch
        {
            HeaderPlacement.Bar when HeaderItems.FoldOnPhones.Contains(entry.Item.Id) => HeaderPlacement.Overflow,
            HeaderPlacement.SecondBar when entry.Item.Id == HeaderItems.User => HeaderPlacement.Bar,
            HeaderPlacement.SecondBar or HeaderPlacement.SecondOverflow => HeaderPlacement.Overflow,
            _ => placement,
        };
    }

    // the assistant's item is there only while the administrator chose the app bar for it
    private bool Shown(HeaderItem item) =>
        (item.Id != HeaderItems.Assistant || Themes.ClientSettings.GetValueOrDefault(AiSettingNames.Display) == AssistantDisplay.AppBar)
        && (item.Link is null || NavLinkDialog.IsAddress(HrefOf(item)))
        && (_permitted.Contains(item.Id) || !_restricted.Any(r => r.Id == item.Id));

    // a link has its own address; an entry of a module only has one while the user may open it
    private string? HrefOf(HeaderItem item) => item.Link is { Target: { } target } ? _hrefs.GetValueOrDefault(target) : item.Link?.Href;

    // as an entry of the navigation: in a new tab a page of the app without its layout, in the layout another site in the frame page
    private (string? Href, bool NewTab) Open(HeaderItem item)
    {
        var href = HrefOf(item);
        var opens = HeaderItems.Opens(item.Link!, Targets);
        if (href is null)
        {
            return (null, false);
        }

        if (opens == NavOpenMode.Standalone)
        {
            return (NavigationItems.StandaloneHref(href, false), true);
        }

        return (NavigationItems.InFrame(opens, href, false) ? Links.Href(NavigationItems.FrameHref(HeaderItems.FrameKey(item.Id))) ?? href : href, false);
    }

    protected override void OnInitialized()
    {
        foreach (var provider in Targets)
        {
            provider.Changed += ReloadTargets;
        }

        Preferences.Changed += Refresh;
        Themes.Changed += SettingsChanged;
        Permissions.Changed += PermissionsChanged;
        Lineage.Changed += PermissionsChanged;
        Arrange();
    }

    public void Dispose()
    {
        Preferences.Changed -= Refresh;
        Themes.Changed -= SettingsChanged;
        Permissions.Changed -= PermissionsChanged;
        Lineage.Changed -= PermissionsChanged;
        _disposed = true;
        _pending?.Cancel();
        _pending?.Dispose();
        foreach (var provider in Targets)
        {
            provider.Changed -= ReloadTargets;
        }
    }

    private void Arrange()
    {
        _settings = Themes.ClientSettings;
        _layout = HeaderLayout.From(_settings);
        var configured = HeaderItems.Parse(_settings.GetValueOrDefault(HeaderSettings.Items));
        _arranged = HeaderItems.Arrange(HeaderItems.All(Contributors), configured);
        // the account menu is for everyone: without it nobody signs out
        _restricted = configured.Where(c => c.Id != HeaderItems.User && !c.Rule.IsEmpty).DistinctBy(c => c.Id).ToList();
        _ = CheckPermissionsAsync();
        _ = ResolveTargetsAsync();
    }

    private async Task ResolveTargetsAsync()
    {
        var arranged = _arranged;
        var hrefs = await NavigationTargets.ResolveAsync(Targets, arranged.Select(a => a.Item.Link?.Target).OfType<string>(), Logger);
        if (ReferenceEquals(arranged, _arranged))
        {
            _hrefs = hrefs;
            Refresh();
        }
    }

    // a burst of signals (reports shared, unshared) resolves once
    private void ReloadTargets() => InvokeAsync(async () =>
    {
        if (_disposed)
        {
            return;
        }

        var previous = _pending;
        previous?.Cancel();
        var pending = _pending = new CancellationTokenSource();
        previous?.Dispose();
        try
        {
            await Task.Delay(TimeSpan.FromMilliseconds(250), pending.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (!_disposed)
        {
            await ResolveTargetsAsync();
        }
    });

    // restricted items stay hidden until the check allows them, so nobody sees an item flash that is not for them
    private async Task CheckPermissionsAsync()
    {
        var restricted = _restricted;
        if (restricted.Count == 0)
        {
            return;
        }

        var permitted = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in restricted)
        {
            if (await VisibleFor.PassesAsync(item.Rule, Permissions, Lineage))
            {
                permitted.Add(item.Id);
            }
        }

        if (ReferenceEquals(restricted, _restricted))
        {
            _permitted = permitted;
            Refresh();
        }
    }

    private void PermissionsChanged() => _ = CheckPermissionsAsync();

    private void SettingsChanged()
    {
        if (!ReferenceEquals(_settings, Themes.ClientSettings))
        {
            Arrange();
        }

        Refresh();
    }

    private void Refresh() => InvokeAsync(StateHasChanged);

    private Task OpenSearchAsync() => _palette?.OpenAsync() ?? Task.CompletedTask;

    // the bars show only with the layout, so this page is never one without it already
    // on the frame page the framed page itself, as it is; any other page of the app without its layout
    private async Task OpenStandaloneAsync()
    {
        var address = NavigationItems.WithEmbed(Nav.Uri);
        // the frame page where the app has it (Replace), not at all while it is turned off
        var frame = Links.Href(NavigationItems.FrameHref(string.Empty))?.Split('?')[0];
        if (frame is not null && string.Equals("/" + Nav.ToBaseRelativePath(Nav.Uri).Split('?', '#')[0], frame, StringComparison.OrdinalIgnoreCase)
            && System.Web.HttpUtility.ParseQueryString(new Uri(Nav.Uri).Query)["entry"] is { } key
            && await Visible.FramedAsync((await Authentication.GetAuthenticationStateAsync()).User, key) is { Href: { } framed })
        {
            address = framed;
        }

        await JS.InvokeVoidAsync("open", address, "_blank", "noopener,noreferrer");
    }

    private Task ShowAboutAsync() => Dialogs.ShowExAsync<AboutDialog>(string.Empty, new DialogParameters(), Data.EditDialogExtensions.RightSheet());
}
