using System.Text.Json;
using Microsoft.JSInterop;

namespace Coworkee.Widgets;

/// <summary>
/// The session of the developer portal's "as me" preview (<see cref="WidgetConfig.Bff"/>): the app's own sign-in at its backend, which the loader
/// asked once (<c>/bff/user</c>, <c>cw._bffUser</c>). There is no token and no key; the calls go with the backend's cookie. Signing in and out
/// belongs to the app, not to the preview.
/// </summary>
internal sealed class BffWidgetSession : IWidgetSession
{
    private readonly string? _name;
    private readonly string? _id;

    public BffWidgetSession(IJSRuntime js)
    {
        if (((IJSInProcessRuntime)js).Invoke<JsonElement>("cw._bffUser") is { ValueKind: JsonValueKind.Object } user)
        {
            IsSignedIn = true;
            _name = user.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String ? name.GetString() : null;
            _id = user.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String ? id.GetString() : null;
        }
    }

    public string? AccessToken => null;

    public bool IsSignedIn { get; }

    public string? UserName => _name;

    public string? UserId => IsSignedIn ? _id : null;

    public bool KeyRefused => false;

    public event Action? Changed
    {
        add { }
        remove { }
    }

    public void RefuseKey()
    {
    }

    public Task<bool> LoginAsync(bool silent = false) => Task.FromResult(false);

    public Task LogoutAsync() => Task.CompletedTask;
}
