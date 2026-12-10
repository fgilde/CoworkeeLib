using System.Net;
using System.Net.Http.Headers;
using Coworkee.Contracts.Identity;

namespace Coworkee.Widgets;

/// <summary>
/// Sends the signed-in user's token, else the page's key, to the API only (the origin of <see cref="WidgetConfig.ApiBase"/>): an absolute address on
/// another host gets neither. A 401 with the key marks it refused (<see cref="IWidgetSession.RefuseKey"/>).
/// </summary>
public sealed class WidgetAuthHandler(IWidgetSession session, WidgetConfig config) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (!ToApi(request.RequestUri))
        {
            return await base.SendAsync(request, cancellationToken);
        }

        var token = session.AccessToken;
        var key = token is null && !string.IsNullOrEmpty(config.Key) ? config.Key : null;
        if (token is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        else if (key is not null)
            request.Headers.Add(ApiKeyDefaults.Header, key);

        var response = await base.SendAsync(request, cancellationToken);
        if (key is not null && response.StatusCode == HttpStatusCode.Unauthorized)
            session.RefuseKey();
        return response;
    }

    private bool ToApi(Uri? target) =>
        target is not null && (!target.IsAbsoluteUri
            || (Uri.TryCreate(config.ApiBase, UriKind.Absolute, out var api) && Uri.Compare(target, api, UriComponents.SchemeAndServer, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) == 0));
}
