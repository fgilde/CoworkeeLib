using Coworkee.Client.Blazor.Security;
using Coworkee.Client.Blazor.Theming;
using Coworkee.Contracts.ApiDocs;

namespace Coworkee.Client.Blazor.Api;

/// <summary>
/// The API docs info (<see cref="ICoworkeeApi.GetApiDocsAsync"/>) for the entries Overview, Reference and SDKs: read once per menu, palette and assistant,
/// again after the client settings reloaded (a settings change reaches every client), after the user's permissions changed (a refusal may be a grant
/// now) and after the API could not be reached.
/// </summary>
public sealed class ApiDocsStore : IDisposable
{
    private readonly ICoworkeeApi _api;
    private readonly ThemeService _themes;
    private readonly PermissionStore _permissions;
    private Task<ApiDocsDto?>? _docs;
    private object? _settings;

    public ApiDocsStore(ICoworkeeApi api, ThemeService themes, PermissionStore permissions)
    {
        (_api, _themes, _permissions) = (api, themes, permissions);
        // the menu rebuilds on the same signal, debounced, so it reads after this
        _permissions.Changed += Forget;
    }

    /// <summary>Null while this visitor may not read the docs (off: 404, not for him: 401/403).</summary>
    public Task<ApiDocsDto?> GetAsync()
    {
        // ThemeService replaces its ClientSettings on every reload
        if (_docs is null || _docs.IsFaulted || _docs.IsCanceled || !ReferenceEquals(_settings, _themes.ClientSettings))
        {
            _settings = _themes.ClientSettings;
            _docs = ReadAsync();
        }

        return _docs;
    }

    private async Task<ApiDocsDto?> ReadAsync()
    {
        try
        {
            return await _api.GetApiDocsAsync() is { Url.Length: > 0 } docs ? docs : null;
        }
        catch (ApiException)
        {
            return null;
        }
    }

    public void Dispose() => _permissions.Changed -= Forget;

    private void Forget() => _docs = null;
}
