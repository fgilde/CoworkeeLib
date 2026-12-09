using Coworkee.AspNetCore.Http;
using Coworkee.AspNetCore.RateLimiting;
using Coworkee.Contracts.Widgets;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Widgets.Server;

public static class WidgetEndpointExtensions
{
    /// <summary>
    /// Opens the endpoints to anonymous widgets on other sites: CORS after the widget origins (<see cref="WidgetCors.Anonymous"/>), the rate limits per
    /// visitor and per site (<see cref="CoworkeeRateLimitOptions.Widgets"/>, <see cref="CoworkeeRateLimitOptions.WidgetsOrigin"/>, values from
    /// <see cref="WidgetServerOptions.Anonymous"/>), and 403 for anonymous calls from a site <see cref="WidgetOriginSet.MayUseAnonymous"/> refuses (the
    /// app's own pages pass) or from an address outside the allowed IP ranges. Callers with a valid key or token are not anonymous: their key's own
    /// rules apply. <paramref name="captcha"/> also asks for the widget captcha when one is chosen (<see cref="WidgetCaptchaFilter"/>).
    /// </summary>
    /// <remarks>The <c>Origin</c> header is a browser's: a script outside a browser sends none and passes the origin check, the IP ranges and rate limits still apply.</remarks>
    public static TBuilder AllowWidgetAnonymous<TBuilder>(this TBuilder builder, bool captcha = false)
        where TBuilder : IEndpointConventionBuilder
    {
        builder.AllowAnonymous()
            .RequireCors(WidgetCors.Anonymous)
            .RequireCoworkeeRateLimits(CoworkeeRateLimitOptions.Widgets, CoworkeeRateLimitOptions.WidgetsOrigin)
            .AddEndpointFilter(static async (invocation, next) => await RefusedAsync(invocation.HttpContext) ?? await next(invocation));
        if (captcha)
        {
            builder.AddEndpointFilter(new WidgetCaptchaFilter());
        }

        return builder;
    }

    private static async Task<IResult?> RefusedAsync(HttpContext http)
    {
        if (http.User.Identity?.IsAuthenticated == true)
        {
            return null;
        }

        var set = await http.RequestServices.GetRequiredService<WidgetOrigins>().CurrentAsync(http.RequestAborted);
        // "null" (sandboxed frames, files) or garbage counts as a foreign site
        var origin = http.Request.Headers.Origin.ToString();
        var own = WidgetOrigin.Normalize(origin) is { } normalized && RequestOrigin.IsRequestOrigin(http, normalized);
        if (origin.Length > 0 && !own && !set.MayUseAnonymous(origin))
        {
            return Forbidden("widgets.origin_refused", "This site may not use the anonymous web components.");
        }

        return set.MayUseAnonymousFrom(RequestOrigin.ClientAddress(http))
            ? null
            : Forbidden("widgets.address_refused", "The anonymous web components do not answer this address.");
    }

    private static IResult Forbidden(string code, string title) =>
        TypedResults.Problem(title: title, statusCode: StatusCodes.Status403Forbidden, extensions: new Dictionary<string, object?>(StringComparer.Ordinal) { ["code"] = code });
}
