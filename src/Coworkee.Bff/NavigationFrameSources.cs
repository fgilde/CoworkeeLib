using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Coworkee.Contracts.Settings;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace Coworkee.Bff;

/// <summary>
/// The origins of the entries of the navigation and the app bar that show another site in the layout (<see cref="NavigationSettings.FrameSources"/>), for the
/// <c>frame-src</c> of the web app's pages. The navigation is the installation's and applies to signed-in users, so it is read with a signed-in
/// visitor's token and cached for everyone; a change reaches pages loaded after <see cref="Fresh"/>.
/// </summary>
public sealed partial class NavigationFrameSources(IHttpClientFactory http, IMemoryCache cache, ILogger<NavigationFrameSources> logger)
{
    private const string Key = "coworkee:navigation-frame-sources";

    private static readonly TimeSpan Fresh = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan Retry = TimeSpan.FromSeconds(5);

    public async Task<IReadOnlyList<string>> GetAsync(HttpContext context)
    {
        if (context.User.Identity?.IsAuthenticated != true)
        {
            return [];
        }

        return await cache.GetOrCreateAsync(Key, async entry =>
        {
            var sources = await LoadAsync(context);
            entry.AbsoluteExpirationRelativeToNow = sources is null ? Retry : Fresh;
            return sources ?? [];
        }) ?? [];
    }

    private async Task<IReadOnlyList<string>?> LoadAsync(HttpContext context)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "api/v1/settings/client");
            if (await context.GetTokenAsync("access_token") is { } token)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }

            // a shared answer: only the client's timeout ends the call, never one visitor leaving
            using var response = await http.CreateClient(LoadingScreenSource.Client).SendAsync(request, CancellationToken.None);
            return response.IsSuccessStatusCode
                && await response.Content.ReadFromJsonAsync<Dictionary<string, string?>>(JsonSerializerOptions.Web, CancellationToken.None) is { } settings
                ? NavigationSettings.FrameSources(settings.GetValueOrDefault(NavigationSettings.Items), settings.GetValueOrDefault(HeaderSettings.Items))
                : null;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException)
        {
            Unavailable(logger, exception);
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "The pages allow no frames of the navigation's own links for now: the API did not answer.")]
    private static partial void Unavailable(ILogger logger, Exception exception);
}
