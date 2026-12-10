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
        widgets.MapGet("/", (IDispatcher d, CancellationToken ct) => d.SendAsync(new GetWidgetsInfo(), ct).ToHttpResult()).AllowAnonymous();
        widgets.MapGet("/boot", (string? culture, string? theme, IDispatcher d, CancellationToken ct) => d.SendAsync(new GetWidgetBoot(culture, theme), ct).ToHttpResult())
            .AllowWidgetAnonymous();
        widgets.MapGet("/captcha", (IDispatcher d, CancellationToken ct) => d.SendAsync(new GetWidgetCaptcha(), ct).ToHttpResult()).AllowWidgetAnonymous();
    }
}
