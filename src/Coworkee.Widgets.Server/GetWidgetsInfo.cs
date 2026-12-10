using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.AspNetCore.Http;
using Coworkee.Contracts.Widgets;
using Coworkee.Core.Results;
using Coworkee.OData;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace Coworkee.Widgets.Server;

[NoPermissionRequired("the manifest is public; the widgets check their own data access")]
public sealed record GetWidgetsInfo : IQuery<Result<WidgetsInfoDto>>;

internal sealed class GetWidgetsInfoHandler(
    WidgetManifestDto manifest, IOptions<WidgetServerOptions> options, IHttpContextAccessor http, IServiceProvider services, ODataEntityRegistry? sets = null)
    : IHandler<GetWidgetsInfo, Result<WidgetsInfoDto>>
{
    // the sets the caller may read, as the OData endpoint decides it: an anonymous caller learns none of the app's set names (realtime needs a sign-in)
    public async Task<Result<WidgetsInfoDto>> HandleAsync(GetWidgetsInfo query, CancellationToken cancellationToken)
    {
        var readable = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var set in (sets?.Entities ?? []).DistinctBy(s => s.EntitySet, StringComparer.OrdinalIgnoreCase))
        {
            if (await ODataEntityAccess.IsGrantedAsync(services, set.EntityType, cancellationToken))
            {
                readable[set.EntitySet] = set.EntityType.Name;
            }
        }

        return new WidgetsInfoDto(BaseUrl(options.Value, http.HttpContext?.Request), manifest, readable);
    }

    private static string BaseUrl(WidgetServerOptions options, HttpRequest? request) => PublicRoot(options, request) + options.BasePath.TrimEnd('/');

    /// <summary>
    /// The API's address without trailing slash: <see cref="WidgetServerOptions.PublicUrl"/>, else the scheme and host the visitor asked for (behind
    /// trusted proxies the forwarded ones, see <see cref="RequestOrigin"/>), else (MCP, jobs) empty: the addresses are then relative to the API and work
    /// only on the app's own pages (documented with <c>PublicUrl</c>).
    /// </summary>
    internal static string PublicRoot(WidgetServerOptions options, HttpRequest? request)
    {
        if (options.PublicUrl is { Length: > 0 } url)
        {
            return url.TrimEnd('/');
        }

        if (request is null)
        {
            return ""; // no request (MCP, jobs): relative to the API
        }

        // a forwarded host carries no port (the proxy's default one); the request's own host keeps its port
        var host = RequestOrigin.Host(request.HttpContext);
        return $"{RequestOrigin.Scheme(request.HttpContext)}://{(string.Equals(host, request.Host.Host.TrimEnd('.'), StringComparison.OrdinalIgnoreCase) ? request.Host.Value : host)}";
    }
}
