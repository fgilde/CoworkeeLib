using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Widgets;
using Coworkee.Core.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace Coworkee.Widgets.Server;

/// <summary>
/// Pages of <paramref name="Origin"/> may sign in to the widgets: <see cref="WidgetOriginSet.MayLogin"/> (listed, a publishable key's or the app's own).
/// <paramref name="Key"/> is the page's key; key origins count for every key, so it changes nothing yet.
/// </summary>
[NoPermissionRequired("the login page asks before it signs in; answers only yes or no")]
public sealed record CheckWidgetOrigin(string? Origin, string? Key) : IQuery<Result<WidgetOriginCheckDto>>;

internal sealed class CheckWidgetOriginHandler(WidgetOrigins origins, IOptions<WidgetServerOptions> options, IHttpContextAccessor http)
    : IHandler<CheckWidgetOrigin, Result<WidgetOriginCheckDto>>
{
    public async Task<Result<WidgetOriginCheckDto>> HandleAsync(CheckWidgetOrigin query, CancellationToken cancellationToken) =>
        new WidgetOriginCheckDto(query.Origin is { } origin && (await origins.CurrentAsync(cancellationToken)).MayLogin(origin), AppName(options.Value, http.HttpContext?.Request));

    /// <summary><see cref="WidgetServerOptions.AppName"/>, else the API's host as the browser knows it.</summary>
    internal static string AppName(WidgetServerOptions options, HttpRequest? request) =>
        options.AppName is { Length: > 0 } name ? name
        : Uri.TryCreate(GetWidgetsInfoHandler.PublicRoot(options, request), UriKind.Absolute, out var root) ? root.Host
        : request?.Host.Host ?? string.Empty;
}
