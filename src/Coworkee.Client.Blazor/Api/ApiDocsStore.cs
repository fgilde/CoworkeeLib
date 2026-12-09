using Coworkee.Client.Blazor.Theming;
using Coworkee.Contracts.ApiDocs;

namespace Coworkee.Client.Blazor.Api;

/// <summary>
/// The API docs info (<see cref="ICoworkeeApi.GetApiDocsAsync"/>) for the entries Overview, Reference and SDKs: read once per menu, palette and assistant,
/// again after the client settings reloaded (a settings change reaches every client) and after the API could not be reached.
/// </summary>
public sealed class ApiDocsStore(ICoworkeeApi api, ThemeService themes)
{
    private Task<ApiDocsDto?>? _docs;
    private object? _settings;

    /// <summary>Null while this visitor may not read the docs (off: 404, not for him: 401/403).</summary>
    public Task<ApiDocsDto?> GetAsync()
    {
        // ThemeService replaces its ClientSettings on every reload
        if (_docs is null || _docs.IsFaulted || _docs.IsCanceled || !ReferenceEquals(_settings, themes.ClientSettings))
        {
            _settings = themes.ClientSettings;
            _docs = ReadAsync();
        }

        return _docs;
    }

    private async Task<ApiDocsDto?> ReadAsync()
    {
        try
        {
            return await api.GetApiDocsAsync() is { Url.Length: > 0 } docs ? docs : null;
        }
        catch (ApiException)
        {
            return null;
        }
    }
}
