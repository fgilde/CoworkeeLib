using Coworkee.Application.Messaging;
using Coworkee.AspNetCore.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Coworkee.Widgets.Server;

internal static class WidgetInfoEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var widgets = app.MapCoworkeeApi("/api/v1/widgets").WithTags("Widgets");
        widgets.MapGet("/", (bool? columns, IDispatcher d, CancellationToken ct) => d.SendAsync(new GetWidgetsInfo(columns == true), ct).ToHttpResult()).AllowAnonymous();
        widgets.MapGet("/boot", (string? culture, string? theme, IDispatcher d, CancellationToken ct) => d.SendAsync(new GetWidgetBoot(culture, theme), ct).ToHttpResult())
            .AllowWidgetAnonymous();
        // no-store: the proof of work's puzzle is single use, no cache in between may hand it out twice
        widgets.MapGet("/captcha", async (IDispatcher d, HttpContext http, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            return await d.SendAsync(new GetWidgetCaptcha(), ct).ToHttpResult();
        }).AllowWidgetAnonymous();
    }
}
