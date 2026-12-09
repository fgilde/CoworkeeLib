using Coworkee.Client.Blazor.Theming;
using Coworkee.Contracts.Widgets;

namespace Coworkee.Client.Blazor.Api;

/// <summary>
/// The widgets info of the API (<see cref="ICoworkeeApi.GetWidgetsAsync"/>), read once for the navigation, the command palette, the assistant and the
/// pages that show widgets; read again after the client settings reloaded (a settings change reaches every client) and after a failed read.
/// </summary>
public sealed class WidgetsInfoStore(ICoworkeeApi api, ThemeService themes)
{
    private Task<WidgetsInfoDto?>? _info;
    private object? _settings;

    /// <summary>Null while the API serves no widgets (404, no widgets server module).</summary>
    public Task<WidgetsInfoDto?> GetAsync()
    {
        // ThemeService replaces its ClientSettings on every reload: no event to subscribe, no order against other listeners
        if (_info is null || _info.IsFaulted || _info.IsCanceled || !ReferenceEquals(_settings, themes.ClientSettings))
        {
            _settings = themes.ClientSettings;
            _info = api.GetWidgetsAsync();
        }

        return _info;
    }

    /// <summary>Whether the API serves widgets.</summary>
    public async Task<bool> AvailableAsync() => await GetAsync() is not null;
}
