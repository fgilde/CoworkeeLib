using System.Security.Claims;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Security;
using Coworkee.Widgets;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Client.Blazor.Cms.Widgets;

/// <summary>
/// The sign-in of web components inside the app: the app's own (<see cref="AuthenticationStateProvider"/>). There is no token, the calls go with the
/// app's cookie through its backend, and no key. Signing in and out leaves the page for the app's sign-in and sign-out.
/// </summary>
/// <remarks>
/// The services are read when a widget first asks: the API client's message handler gets a session of its own scope and only reads
/// <see cref="AccessToken"/>, so it must not start a second authentication state.
/// </remarks>
internal sealed class AppWidgetSession(IServiceProvider services) : IWidgetSession, IDisposable
{
    private AuthenticationStateProvider? _authentication;
    private ClaimsPrincipal? _user;

    public string? AccessToken => null;

    public bool IsSignedIn => User.Identity?.IsAuthenticated == true;

    public string? UserName => IsSignedIn && ClientUser.From(User) is var user ? user.DisplayName ?? user.Email ?? User.Identity?.Name : null;

    public string? UserId => IsSignedIn && ClientUser.From(User).UserId is { } id ? id.ToString() : null;

    public bool KeyRefused => false;

    public event Action? Changed;

    private ClaimsPrincipal User
    {
        get
        {
            if (_authentication is null)
            {
                _authentication = services.GetRequiredService<AuthenticationStateProvider>();
                _authentication.AuthenticationStateChanged += Follow;
                Follow(_authentication.GetAuthenticationStateAsync());
            }

            return _user ?? new ClaimsPrincipal();
        }
    }

    // no key inside the app
    public void RefuseKey()
    {
    }

    /// <summary>Goes to the app's sign-in, which comes back to this page; the page reloads signed in, so this call returns false.</summary>
    public Task<bool> LoginAsync(bool silent = false)
    {
        if (!silent)
        {
            var nav = services.GetRequiredService<NavigationManager>();
            nav.NavigateTo(services.GetRequiredService<CoworkeeClientOptions>().SignInHref(nav.ToBaseRelativePath(nav.Uri)), forceLoad: true);
        }

        return Task.FromResult(false);
    }

    /// <summary>Signs out of the app, as its user menu does.</summary>
    public async Task LogoutAsync()
    {
        var logout = await services.GetRequiredService<ICoworkeeApi>().LogoutAsync();
        services.GetRequiredService<NavigationManager>().NavigateTo(logout.Redirect, forceLoad: true);
    }

    private void Follow(Task<AuthenticationState> state)
    {
        if (state.IsCompletedSuccessfully)
        {
            Set(state.Result.User);
            return;
        }

        // the widgets render signed out meanwhile, and render again once the state is known
        _user ??= new ClaimsPrincipal();
        _ = SetWhenKnownAsync(state);
    }

    private async Task SetWhenKnownAsync(Task<AuthenticationState> state)
    {
        try
        {
            Set((await state).User);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // the state stays as it was: signed out until the provider knows better
        }
    }

    // the first state is what the widgets render with; only a later sign-in, sign-out or other user is a change
    private void Set(ClaimsPrincipal user)
    {
        var before = _user is null ? null : ClientUser.From(_user);
        _user = user;
        var now = ClientUser.From(user);
        if (before is not null && (before.IsAuthenticated != now.IsAuthenticated || before.UserId != now.UserId))
        {
            Changed?.Invoke();
        }
    }

    public void Dispose()
    {
        if (_authentication is not null)
        {
            _authentication.AuthenticationStateChanged -= Follow;
        }
    }
}
