using Coworkee.Client.Blazor.Security;
using Coworkee.Client.Blazor.Theming;
using Coworkee.Contracts.Widgets;

namespace Coworkee.Client.Blazor.Api;

/// <summary>
/// The widgets info of the API (<see cref="ICoworkeeApi.GetWidgetsAsync"/>), read once for the navigation, the command palette, the assistant and the
/// pages that show widgets; read again after the client settings reloaded (a settings change reaches every client), after the user's permissions
/// changed (its OData sets are those the caller may read) and after a failed read.
/// </summary>
public sealed class WidgetsInfoStore : IDisposable
{
    private readonly ICoworkeeApi _api;
    private readonly ThemeService _themes;
    private readonly PermissionStore _permissions;
    private Task<WidgetsInfoDto?>? _info;
    private object? _settings;

    public WidgetsInfoStore(ICoworkeeApi api, ThemeService themes, PermissionStore permissions)
    {
        (_api, _themes, _permissions) = (api, themes, permissions);
        // the realtime permission signal (PermissionStore) reaches every client of the user; the pages read on the same signal, after this
        _permissions.Changed += Forget;
    }

    /// <summary>Null while the API serves no widgets (404, no widgets server module).</summary>
    public Task<WidgetsInfoDto?> GetAsync()
    {
        // ThemeService replaces its ClientSettings on every reload: no event to subscribe, no order against other listeners
        if (_info is null || _info.IsFaulted || _info.IsCanceled || !ReferenceEquals(_settings, _themes.ClientSettings))
        {
            _settings = _themes.ClientSettings;
            _info = _api.GetWidgetsAsync();
        }

        return _info;
    }

    /// <summary>Whether the API serves widgets.</summary>
    public async Task<bool> AvailableAsync() => await GetAsync() is not null;

    public void Dispose() => _permissions.Changed -= Forget;

    private void Forget() => _info = null;
}
