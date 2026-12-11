using Coworkee.Client.Blazor.Navigation;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts.Settings;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.JSInterop;

namespace Coworkee.Client.Blazor.Pages;

/// <summary>
/// A page of the server or another site that an entry of the navigation or an own item of the app bar opens in the layout (<c>/view?entry=key</c>), in a
/// frame. Only the entry's key comes from the address: the page shows what that entry the user sees points to (<see cref="VisibleNavigation.FramedAsync"/>),
/// nothing else; an entry he may not see is not found. Follows changes of the navigation, the user's permissions and the targets; says so when the browser
/// did not show the frame (<see cref="OnBlocked"/>).
/// </summary>
public partial class NavFrame : IAsyncDisposable
{
    /// <summary>How long the frame may take to load before the page offers to reload or open it in a new tab.</summary>
    internal static TimeSpan LoadTimeout { get; set; } = TimeSpan.FromSeconds(15);

    private NavEntry? _entry;
    private bool _loaded;
    private int _version;
    private ElementReference _frame;
    private string? _watched;
    private IJSObjectReference? _watch;
    private int _watchToken;
    private DotNetObjectReference<NavFrame>? _self;
    private bool _blocked;
    private bool _disposed;

    [SupplyParameterFromQuery(Name = "entry")] public string? Entry { get; set; }

    [CascadingParameter] private Task<AuthenticationState>? AuthenticationState { get; set; }

    [Inject] private VisibleNavigation Navigation { get; set; } = null!;

    [Inject] private Theming.ThemeService Themes { get; set; } = null!;

    [Inject] private PermissionStore Permissions { get; set; } = null!;

    [Inject] private Coworkee.Client.Blazor.Components.Groups.GroupLineage Lineage { get; set; } = null!;

    [Inject] private IEnumerable<INavigationTargetProvider> Targets { get; set; } = null!;

    [Inject] private NavigationManager Nav { get; set; } = null!;

    [Inject] private IJSRuntime JS { get; set; } = null!;

    [Inject] private Localization.CoworkeeLocalizer L { get; set; } = null!;

    private string Title => _entry!.Contributed is null ? _entry.Title : L[_entry.Title];

    // the framed page's origin; a relative address is this app's
    private string? Origin => _entry?.Href is { } href ? NavigationSettings.Origin(new Uri(new Uri(Nav.BaseUri), href).AbsoluteUri) : null;

    private bool External => Origin is { } origin && !string.Equals(origin, NavigationSettings.Origin(Nav.BaseUri), StringComparison.OrdinalIgnoreCase);

    // as the embed widget; only a contributed page of this app's own server (the API reference needs its scripts and origin) runs without it
    private string? Sandbox => _entry?.Contributed is not null && !External ? null : "allow-scripts allow-same-origin allow-popups allow-forms";

    protected override void OnInitialized()
    {
        Themes.Changed += Reload;
        Permissions.Changed += Reload;
        Lineage.Changed += Reload;
        foreach (var provider in Targets)
        {
            provider.Changed += Reload;
        }
    }

    protected override Task OnParametersSetAsync() => FindAsync();

    private async Task FindAsync()
    {
        var version = ++_version;
        var user = AuthenticationState is null ? new System.Security.Claims.ClaimsPrincipal() : (await AuthenticationState).User;
        // only an entry the frame is for: a page of the app opens as itself, one for a new tab there
        var entry = await Navigation.FramedAsync(user, Entry);
        if (version != _version)
        {
            return;
        }

        // the hint was about the frame of the entry before: another one starts without it
        if (entry?.Href != _entry?.Href)
        {
            _blocked = false;
        }

        _entry = entry;
        _loaded = true;
    }

    private void Reload() => InvokeAsync(async () =>
    {
        await FindAsync();
        StateHasChanged();
    });

    // each framed address is watched once: a blocked frame offers a reload (the policy of the page is from its load) or a new tab
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        var href = _entry?.Href;
        if (href == _watched || _disposed)
        {
            return;
        }

        _watched = href;
        await StopAsync();
        if (href is null || Origin is not { } origin)
        {
            return;
        }

        try
        {
            await using var module = await JS.InvokeAsync<IJSObjectReference>("import", "./_content/Coworkee.Client.Blazor/nav-frame.js");
            _self ??= DotNetObjectReference.Create(this);
            _watch = await module.InvokeAsync<IJSObjectReference>("watch", _frame, origin, (int)LoadTimeout.TotalMilliseconds, ++_watchToken, _self);
        }
        catch (JSDisconnectedException)
        {
        }
    }

    /// <summary>
    /// The browser did not show the frame: its content security policy blocked it (<c>policy</c>) or it did not load in time (<c>timeout</c>).
    /// <paramref name="token"/> is the watch's: an answer of a watch before (another entry, or the same one opened again) is ignored.
    /// </summary>
    [JSInvokable]
    public Task OnBlocked(string reason, int token) => InvokeAsync(() =>
    {
        if (token != _watchToken)
        {
            return;
        }

        _blocked = true;
        StateHasChanged();
    });

    private void ReloadApp() => Nav.Refresh(forceReload: true);

    private async Task StopAsync()
    {
        _blocked = false;
        if (_watch is { } watch)
        {
            _watch = null;
            try
            {
                await watch.InvokeVoidAsync("dispose");
                await watch.DisposeAsync();
            }
            catch (JSDisconnectedException)
            {
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Themes.Changed -= Reload;
        Permissions.Changed -= Reload;
        Lineage.Changed -= Reload;
        foreach (var provider in Targets)
        {
            provider.Changed -= Reload;
        }

        await StopAsync();
        _self?.Dispose();
        GC.SuppressFinalize(this);
    }
}
