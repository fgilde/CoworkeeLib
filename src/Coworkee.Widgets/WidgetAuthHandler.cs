using System.Net;
using System.Net.Http.Headers;
using Coworkee.Contracts.Identity;

namespace Coworkee.Widgets;

/// <summary>Sends the signed-in user's token, else the page's key; a 401 with the key marks it refused (<see cref="IWidgetSession.RefuseKey"/>).</summary>
public sealed class WidgetAuthHandler(IWidgetSession session, WidgetConfig config) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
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
}
