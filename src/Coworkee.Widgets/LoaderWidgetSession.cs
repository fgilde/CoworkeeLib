using Microsoft.JSInterop;

namespace Coworkee.Widgets;

/// <summary>
/// The session of widgets on foreign pages. The key state lives here; the token, sign-in and sign-out belong to the loader
/// (<c>cw._token</c>, <c>cw._login</c>, <c>cw._logout</c>) and its login page. The loader tells the session when the sign-in changes
/// (also through <c>cw.login()</c> / <c>cw.logout()</c> of the page, and when the token runs out), and the widgets render again.
/// </summary>
public sealed class LoaderWidgetSession : IWidgetSession, IDisposable
{
    private readonly IJSInProcessRuntime _js;
    private readonly DotNetObjectReference<LoaderWidgetSession> _self;
    private string? _userName;

    public LoaderWidgetSession(IJSRuntime js)
    {
        _js = (IJSInProcessRuntime)js;
        _self = DotNetObjectReference.Create(this);
        _userName = _js.Invoke<string?>("cw._session", _self);
    }

    /// <summary>The loader's token in memory; null when signed out or when it expires within 30 seconds.</summary>
    public string? AccessToken => _js.Invoke<string?>("cw._token") is { Length: > 0 } token ? token : null;

    public bool IsSignedIn => AccessToken is not null;

    public string? UserName => IsSignedIn ? _userName : null;

    public bool KeyRefused { get; private set; }

    public event Action? Changed;

    public void RefuseKey()
    {
        if (KeyRefused) return;
        KeyRefused = true;
        Changed?.Invoke();
    }

    /// <summary>Opens the loader's sign-in popup; call it from a click (<see cref="CoworkeeWidget"/>'s <c>RequireLoginAsync</c>).</summary>
    public async Task<bool> LoginAsync(bool silent = false) => await _js.InvokeAsync<bool>("cw._login", silent);

    public async Task LogoutAsync() => await _js.InvokeVoidAsync("cw._logout");

    /// <summary>The loader signed in (<paramref name="name"/>) or out (null).</summary>
    [JSInvokable]
    public void OnSignInChanged(string? name)
    {
        _userName = name;
        Changed?.Invoke();
    }

    public void Dispose() => _self.Dispose();
}
