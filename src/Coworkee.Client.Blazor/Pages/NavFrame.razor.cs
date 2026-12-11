using Coworkee.Client.Blazor.Navigation;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;

namespace Coworkee.Client.Blazor.Pages;

/// <summary>
/// A page of the server or another site that an entry of the navigation opens in the layout (<c>/view?entry=key</c>), in a frame. Only the entry's key
/// comes from the address: the page shows what that entry of the navigation the user sees points to, nothing else; an entry he may not see is not found.
/// Follows changes of the navigation, the user's permissions and the targets.
/// </summary>
public partial class NavFrame : IDisposable
{
    private NavEntry? _entry;
    private bool _loaded;
    private int _version;

    [SupplyParameterFromQuery(Name = "entry")] public string? Entry { get; set; }

    [CascadingParameter] private Task<AuthenticationState>? AuthenticationState { get; set; }

    [Inject] private VisibleNavigation Navigation { get; set; } = null!;

    [Inject] private Theming.ThemeService Themes { get; set; } = null!;

    [Inject] private PermissionStore Permissions { get; set; } = null!;

    [Inject] private Coworkee.Client.Blazor.Components.Groups.GroupLineage Lineage { get; set; } = null!;

    [Inject] private IEnumerable<INavigationTargetProvider> Targets { get; set; } = null!;

    [Inject] private NavigationManager Nav { get; set; } = null!;

    [Inject] private Localization.CoworkeeLocalizer L { get; set; } = null!;

    private string Title => _entry!.Contributed is null ? _entry.Title : L[_entry.Title];

    private bool External => WebAddress.IsWeb(_entry?.Href) && new Uri(_entry!.Href!).Authority != new Uri(Nav.BaseUri).Authority;

    // as the embed widget: another site keeps its own origin; a page of this server gets no sandbox (scripts and its origin together would lift it anyway)
    private string? Sandbox => External ? "allow-scripts allow-same-origin allow-popups allow-forms" : null;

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
        var (_, entries) = await Navigation.BuildAsync(user);
        if (version != _version)
        {
            return;
        }

        // only an entry the frame is for: a page of the app opens as itself, one for a new tab there
        _entry = entries.FirstOrDefault(e => string.Equals(e.Key, Entry, StringComparison.OrdinalIgnoreCase) && NavigationItems.InFrame(e.OpenMode, e.Href, e.ForceLoad));
        _loaded = true;
    }

    private void Reload() => InvokeAsync(async () =>
    {
        await FindAsync();
        StateHasChanged();
    });

    public void Dispose()
    {
        Themes.Changed -= Reload;
        Permissions.Changed -= Reload;
        Lineage.Changed -= Reload;
        foreach (var provider in Targets)
        {
            provider.Changed -= Reload;
        }
    }
}
