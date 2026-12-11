using Coworkee.Client.Blazor.Cms.Api;
using Coworkee.Client.Blazor.Components;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Cms;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;

namespace Coworkee.Client.Blazor.Cms.Pages;

/// <summary>
/// A page at <c>/{BasePath}/{slug}</c>, also for signed-out visitors. Without layout only the page shows (<see cref="LayoutState.SetBare"/>); opened
/// directly, the layout waits for that answer (<see cref="LayoutAfterLoadAttribute"/>). It reloads when a page or the roles and groups change, and goes
/// when the user may no longer see it. Web components in the HTML render as their components (<see cref="Widgets.CmsHtml"/>).
/// </summary>
public partial class CmsPageView : IDisposable
{
    private CmsPageViewDto? _page;
    private bool _notFound;
    private string? _loaded;

    // cancelled when the view goes: a late answer must not strip the layout from the next page or send it to the sign-in
    private readonly CancellationTokenSource _gone = new();

    /// <summary>The page's slug, e.g. <c>help/getting-started</c>.</summary>
    [Parameter] public string? Slug { get; set; }

    [Inject] private ICmsApi Api { get; set; } = null!;

    [Inject] private CmsNavigationTargets Pages { get; set; } = null!;

    [Inject] private LayoutState Layout { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private NavigationManager Nav { get; set; } = null!;

    [Inject] private CoworkeeClientOptions ClientOptions { get; set; } = null!;

    [Inject] private AuthenticationStateProvider Authentication { get; set; } = null!;

    protected override void OnInitialized()
    {
        Pages.Changed += Reload;
        Pages.Follow();
    }

    protected override async Task OnParametersSetAsync()
    {
        // another page in the same view (a link from one page to another)
        if (Slug != _loaded)
        {
            _loaded = Slug;
            _page = null;
            _notFound = false;
            await LoadAsync();
        }
    }

    private async Task LoadAsync()
    {
        var slug = Slug ?? string.Empty;
        var gone = _gone.Token;
        CmsPageViewDto? page;
        try
        {
            page = await Api.GetPageAsync(slug, gone);
        }
        catch (OperationCanceledException) when (gone.IsCancellationRequested)
        {
            return;
        }

        if (gone.IsCancellationRequested || slug != Slug)
        {
            return;
        }

        _page = page;
        _notFound = page is null;
        Layout.SetBare(page is { WithLayout: false });

        // the server does not tell a missing page from one the visitor may not see: signed out, the sign-in may open it
        if (page is null && (await Authentication.GetAuthenticationStateAsync()).User.Identity?.IsAuthenticated != true && !gone.IsCancellationRequested)
        {
            Nav.NavigateTo(ClientOptions.SignInHref(Nav.ToBaseRelativePath(Nav.Uri)), forceLoad: true);
        }
    }

    private void Reload() => InvokeAsync(async () =>
    {
        await LoadAsync();
        StateHasChanged();
    });

    public void Dispose()
    {
        Pages.Changed -= Reload;
        // not disposed: a reload queued before this still reads the token (a source without timer holds nothing to free)
        _gone.Cancel();
    }
}
