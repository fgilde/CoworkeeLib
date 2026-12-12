using Coworkee.Client.Blazor.Layout;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Client.Blazor.Theming;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.Components;

/// <summary>The admin chrome (app bars, navigation drawer, assistant) inside <see cref="CoworkeeAppShell"/>, which does startup and providers.</summary>
public partial class CoworkeeLayout : IAsyncDisposable
{
    private bool _drawer = true;
    private readonly Guid _viewport = Guid.NewGuid();
    private bool _phone;

    // the layout lives on while the user navigates, so the first address decides: ?embed=1 shows the page without app bar, menu and assistant
    private bool _embedded;

    [Inject] private IBrowserViewportService Viewport { get; set; } = null!;

    [Inject] private NavigationManager Nav { get; set; } = null!;

    [Inject] private ThemeService ThemeService { get; set; } = null!;

    [Inject] private LayoutPreferences Preferences { get; set; } = null!;

    [Inject] private Localization.CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private LayoutState State { get; set; } = null!;

    [Inject] private CoworkeePages Pages { get; set; } = null!;

    // only the page: ?embed=1, or the page asked for it
    private bool Bare => _embedded || State.Bare;

    protected override void OnInitialized()
    {
        _embedded = System.Web.HttpUtility.ParseQueryString(new Uri(Nav.Uri).Query)["embed"] == "1";
        // before the chrome renders: a page without layout must not start it (the page sets Bare either way once it loaded)
        if (WaitsForPage((Body?.Target as RouteView)?.RouteData.PageType))
        {
            State.WaitingForPage = true;
            State.SetBare(true);
        }

        ThemeService.Changed += Refresh;
        State.Changed += Refresh;
        Preferences.Changed += FollowPin;
        Nav.LocationChanged += CloseOnPhone;
        if (Surface is { } surface)
        {
            surface.Revealing += OpenDrawerAsync;
        }
    }

    [Inject] private IServiceProvider Services { get; set; } = null!;

    private Coworkee.Client.Blazor.Ai.AssistantSurface? Surface => Services.GetService(typeof(Coworkee.Client.Blazor.Ai.AssistantSurface)) as Coworkee.Client.Blazor.Ai.AssistantSurface;

    // the assistant shows a menu entry: a closed (or mini) drawer opens
    private Task OpenDrawerAsync(string anchor) => anchor.StartsWith("nav:", StringComparison.Ordinal) || anchor.StartsWith("navgroup:", StringComparison.Ordinal)
        ? InvokeAsync(() =>
        {
            if (!_drawer)
            {
                _drawer = true;
                StateHasChanged();
            }
        })
        : Task.CompletedTask;

    // the router's page known at last (AuthorizeRouteView first renders a layout around its Authorizing content, maybe another instance than the page's):
    // an app page that won the address of a library page waiting for its load gets the chrome back; a waiting page decides itself
    protected override void OnParametersSet()
    {
        if (State.WaitingForPage && Body?.Target is RouteView { RouteData.PageType: var page })
        {
            State.WaitingForPage = false;
            if (!WaitsForPage(page))
            {
                State.SetBare(false);
            }
        }
    }

    // the page the router renders carries [LayoutAfterLoad]; for the library's pages (CoworkeePageHost) the one it serves at this address. The router
    // hands the layout its page through Body (RouteView's delegate); before it is known (authorizing, a NotFound fragment) the library's pages decide.
    // An app page at the same address as a library page wins the route and keeps the chrome
    private bool WaitsForPage(Type? routed)
    {
        var page = routed ?? typeof(CoworkeePageHost);
        if (page == typeof(CoworkeePageHost))
        {
            page = Pages.Match(Nav.ToBaseRelativePath(Nav.Uri))?.Component;
        }

        return page?.IsDefined(typeof(LayoutAfterLoadAttribute), true) == true;
    }

    // phones have no room for the mini strip: the menu is an overlay that closes after each navigation
    private bool Pinned => Preferences.Pinned && !_phone;

    // phones get one bar at the top
    private HeaderLayout Bars => _phone ? HeaderLayout.Default : HeaderLayout.From(ThemeService.ClientSettings);

    // the navigation carries the app's name and menu button when it runs beside the app bar or no bar runs across the window
    private bool DrawerHead => Pinned && (ThemeService.Theme.NavBesideAppBar || Bars.BrandBar is null);

    private DrawerClipMode ClipMode => Pinned && !DrawerHead && Bars.Has(HeaderPosition.Top) ? DrawerClipMode.Always : DrawerClipMode.Never;

    private string LayoutClass
    {
        get
        {
            var bars = Bars;
            string?[] classes =
            [
                bars.Has(HeaderPosition.Top) ? null : "cw-no-top-bar",
                bars.Has(HeaderPosition.Bottom) ? "cw-bar-bottom" : null,
                bars.Has(HeaderPosition.Left) ? "cw-bar-left" : null,
                bars.Has(HeaderPosition.Right) ? "cw-bar-right" : null,
            ];
            return string.Join(' ', classes.Where(c => c is not null));
        }
    }

    private void ToggleDrawer() => _drawer = !_drawer;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await Viewport.SubscribeAsync(_viewport, FollowViewport, new MudBlazor.Services.ResizeOptions { NotifyOnBreakpointOnly = true }, fireImmediately: true);
        }
    }

    public async ValueTask DisposeAsync()
    {
        ThemeService.Changed -= Refresh;
        State.Changed -= Refresh;
        Preferences.Changed -= FollowPin;
        Nav.LocationChanged -= CloseOnPhone;
        if (Surface is { } surface)
        {
            surface.Revealing -= OpenDrawerAsync;
        }

        try
        {
            await Viewport.UnsubscribeAsync(_viewport);
        }
        catch (Microsoft.JSInterop.JSDisconnectedException)
        {
        }
    }

    private void FollowViewport(BrowserViewportEventArgs args)
    {
        // an unknown window size (no browser to measure) counts as wide
        var phone = args.Breakpoint == Breakpoint.Xs && args.BrowserWindowSize?.Width > 0;
        if (phone == _phone)
        {
            return;
        }

        _phone = phone;
        _drawer = !phone;
        InvokeAsync(StateHasChanged);
    }

    private void CloseOnPhone(object? sender, Microsoft.AspNetCore.Components.Routing.LocationChangedEventArgs args)
    {
        if (_phone && _drawer)
        {
            _drawer = false;
            InvokeAsync(StateHasChanged);
        }
    }

    private void FollowPin() => InvokeAsync(() =>
    {
        // unpinning a closed mini drawer would hide the menu completely, so it opens as overlay
        if (!Preferences.Pinned && !_drawer)
        {
            _drawer = true;
        }

        StateHasChanged();
    });

    // the bars and the drawer follow the header settings and the theme
    private void Refresh() => InvokeAsync(StateHasChanged);
}
