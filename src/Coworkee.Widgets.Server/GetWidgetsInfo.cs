using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Widgets;
using Coworkee.Core.Results;
using Coworkee.OData;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace Coworkee.Widgets.Server;

[NoPermissionRequired("the manifest is public; the widgets check their own data access")]
public sealed record GetWidgetsInfo : IQuery<Result<WidgetsInfoDto>>;

internal sealed class GetWidgetsInfoHandler(WidgetManifestDto manifest, IOptions<WidgetServerOptions> options, IHttpContextAccessor http, ODataEntityRegistry? sets = null)
    : IHandler<GetWidgetsInfo, Result<WidgetsInfoDto>>
{
    public Task<Result<WidgetsInfoDto>> HandleAsync(GetWidgetsInfo query, CancellationToken cancellationToken) =>
        Task.FromResult<Result<WidgetsInfoDto>>(new WidgetsInfoDto(
            BaseUrl(options.Value, http.HttpContext?.Request),
            manifest,
            (sets?.Entities ?? []).DistinctBy(s => s.EntitySet, StringComparer.OrdinalIgnoreCase).ToDictionary(s => s.EntitySet, s => s.EntityType.Name, StringComparer.OrdinalIgnoreCase)));

    private static string BaseUrl(WidgetServerOptions options, HttpRequest? request) => PublicRoot(options, request) + options.BasePath.TrimEnd('/');

    /// <summary>
    /// The API's address without trailing slash: <see cref="WidgetServerOptions.PublicUrl"/>, else the request's scheme and host, else (MCP, jobs) empty:
    /// the addresses are then relative to the API and work only on the app's own pages (documented with <c>PublicUrl</c>).
    /// </summary>
    internal static string PublicRoot(WidgetServerOptions options, HttpRequest? request) =>
        options.PublicUrl is { Length: > 0 } url ? url.TrimEnd('/') : request is null ? "" : $"{request.Scheme}://{request.Host}"; // no request (MCP, jobs): relative to the API
}
