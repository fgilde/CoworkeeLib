using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.AspNetCore.Http;
using Coworkee.Contracts.Widgets;
using Coworkee.Core.Results;
using Coworkee.OData;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OData.Edm;
using Microsoft.Extensions.Options;

namespace Coworkee.Widgets.Server;

/// <param name="Columns">With the properties of each readable set (<see cref="WidgetsInfoDto.Columns"/>), for the editors; the widgets leave them out.</param>
[NoPermissionRequired("the manifest is public; the widgets check their own data access")]
public sealed record GetWidgetsInfo(bool Columns = false) : IQuery<Result<WidgetsInfoDto>>;

internal sealed class GetWidgetsInfoHandler(
    WidgetManifestDto manifest, IOptions<WidgetServerOptions> options, IHttpContextAccessor http, IServiceProvider services, ODataEntityRegistry? sets = null)
    : IHandler<GetWidgetsInfo, Result<WidgetsInfoDto>>
{
    // the sets the caller may read, as the OData endpoint decides it: an anonymous caller learns none of the app's set names (realtime needs a sign-in)
    public async Task<Result<WidgetsInfoDto>> HandleAsync(GetWidgetsInfo query, CancellationToken cancellationToken)
    {
        var readable = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var columns = query.Columns ? new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase) : null;
        var model = columns is null ? null : services.GetService<IEdmModel>();
        foreach (var set in (sets?.Entities ?? []).DistinctBy(s => s.EntitySet, StringComparer.OrdinalIgnoreCase))
        {
            if (!await ODataEntityAccess.IsGrantedAsync(services, set.EntityType, cancellationToken))
            {
                continue;
            }

            readable[set.EntitySet] = set.EntityType.Name;
            if (columns is not null && model?.EntityContainer?.FindEntitySet(set.EntitySet) is { } edm)
            {
                columns[set.EntitySet] = await ColumnsAsync(edm.EntityType, set.EntityType, cancellationToken);
            }
        }

        return new WidgetsInfoDto(BaseUrl(options.Value, http.HttpContext?.Request), manifest, readable, columns);
    }

    // what $select of the default route takes from the caller and a table can show: single values, without the properties denied to the caller
    private async Task<IReadOnlyList<string>> ColumnsAsync(IEdmEntityType type, Type entityType, CancellationToken cancellationToken)
    {
        var denied = await ODataEntityAccess.DeniedPropertiesAsync(services, entityType, cancellationToken);
        return [.. type.StructuralProperties().Where(p => p.Type.IsPrimitive() || p.Type.IsEnum()).Select(p => p.Name).Where(n => !denied.Contains(n))];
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
