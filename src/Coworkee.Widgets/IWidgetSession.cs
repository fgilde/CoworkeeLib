namespace Coworkee.Widgets;

/// <summary>
/// The sign-in state widgets share: through the loader (<see cref="LoaderWidgetSession"/>) on foreign pages, through the app's own sign-in
/// inside the app.
/// </summary>
public interface IWidgetSession
{
    string? AccessToken { get; }

    bool IsSignedIn { get; }

    string? UserName { get; }

    /// <summary>
    /// Who is signed in, as widgets and the realtime connection compare it to notice another user: through the loader the token's <c>sub</c>,
    /// inside the app the app user's id; null when signed out. Never the display name, which two users may share.
    /// </summary>
    string? UserId => IsSignedIn ? WidgetUser.Of(AccessToken) : null;

    /// <summary>The API refused the page's key (401); widgets show that the key no longer works.</summary>
    bool KeyRefused { get; }

    /// <summary>Called by <see cref="WidgetAuthHandler"/> on a 401 with a key: sets <see cref="KeyRefused"/> and raises <see cref="Changed"/>.</summary>
    void RefuseKey();

    /// <summary>Signs in (a popup through the loader); <paramref name="silent"/> only renews without asking. True when signed in.</summary>
    Task<bool> LoginAsync(bool silent = false);

    Task LogoutAsync();

    /// <summary>The sign-in state or the key state changed; widgets render again.</summary>
    event Action? Changed;
}
