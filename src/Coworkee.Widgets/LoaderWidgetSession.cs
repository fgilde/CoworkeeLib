namespace Coworkee.Widgets;

/// <summary>
/// The session of widgets on foreign pages. The key state lives here; the token, sign-in and sign-out belong to the loader
/// (<c>cw._token</c>, <c>cw._login</c>, <c>cw._logout</c>) and its login page.
/// </summary>
public sealed class LoaderWidgetSession : IWidgetSession
{
    // ponytail: signed out until the loader's login page exists; then AccessToken, LoginAsync and LogoutAsync call cw._token, _login and _logout
    public string? AccessToken => null;

    public bool IsSignedIn => AccessToken is not null;

    public string? UserName => null;

    public bool KeyRefused { get; private set; }

    public event Action? Changed;

    public void RefuseKey()
    {
        if (KeyRefused) return;
        KeyRefused = true;
        Changed?.Invoke();
    }

    public Task<bool> LoginAsync(bool silent = false) => Task.FromResult(false);

    public Task LogoutAsync() => Task.CompletedTask;
}
