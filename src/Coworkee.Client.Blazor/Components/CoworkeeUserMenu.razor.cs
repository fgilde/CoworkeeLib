using Coworkee.Client.Blazor.Api;
using Microsoft.AspNetCore.Components;

namespace Coworkee.Client.Blazor.Components;

public partial class CoworkeeUserMenu : IDisposable
{
    /// <summary>Where the menu opens: cascaded by the app bar the menu sits in.</summary>
    [CascadingParameter] private Navigation.HeaderMenuOrigins? HeaderOrigins { get; set; }

    private Navigation.HeaderMenuOrigins MenuOrigins => HeaderOrigins ?? Navigation.HeaderMenuOrigins.Default;

    [Inject] private Layout.PwaService Pwa { get; set; } = null!;

    [Inject] private ICoworkeeApi Api { get; set; } = null!;

    [Inject] private CoworkeeClientOptions Options { get; set; } = null!;

    [Inject] private Navigation.CoworkeePages Links { get; set; } = null!;

    [Inject] private NavigationManager Nav { get; set; } = null!;

    [Inject] private Localization.CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private People.Presence Presence { get; set; } = null!;

    [CascadingParameter] private Task<Microsoft.AspNetCore.Components.Authorization.AuthenticationState>? AuthenticationState { get; set; }

    protected override void OnInitialized() => Pwa.Changed += Refresh;

    // the own status: away after idle time, the end of a chosen status; once per window
    protected override async Task OnInitializedAsync()
    {
        var user = AuthenticationState is null ? null : (await AuthenticationState).User;
        if (Security.ClientUser.From(user).TryGetUserId(out var me))
        {
            await Presence.StartAsync(me);
        }
    }

    public void Dispose() => Pwa.Changed -= Refresh;

    private void Refresh() => InvokeAsync(StateHasChanged);

    private string SignInHref => Options.SignInHref(Nav.ToBaseRelativePath(Nav.Uri));

    // the BFF has the auth server switch back and returns through its login
    private void StopImpersonation() => Nav.NavigateTo("bff/stop-impersonation?returnUrl=%2F", forceLoad: true);

    private async Task LogoutAsync()
    {
        var logout = await Api.LogoutAsync();
        Nav.NavigateTo(logout.Redirect, forceLoad: true);
    }
}
