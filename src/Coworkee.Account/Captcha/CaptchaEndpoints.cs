using Coworkee.Application.Messaging;
using Coworkee.AspNetCore.Http;
using Coworkee.Contracts.Captcha;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace Coworkee.Account.Captcha;

internal static class CaptchaEndpoints
{
    public static void Map(WebApplication app)
    {
        var api = app.MapCoworkeeApi("/api/v1/captcha").WithTags("Captcha").RequireAuthorization();
        api.MapGet("/providers", (IDispatcher d, CancellationToken ct) => d.SendAsync(new GetCaptchaProviders(), ct).ToHttpResult());
        api.MapPost("/providers", (CaptchaProviderRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new SaveCaptchaProvider(null, body), ct).ToHttpResult());
        api.MapPut("/providers/{id:guid}", (Guid id, CaptchaProviderRequest body, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new SaveCaptchaProvider(id, body), ct).ToHttpResult());
        api.MapDelete("/providers/{id:guid}", (Guid id, IDispatcher d, CancellationToken ct) => d.SendAsync(new DeleteCaptchaProvider(id), ct).ToHttpResult());
        api.MapPost("/providers/{id:guid}/test", (Guid id, CaptchaTestRequest body, HttpContext http, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new TestCaptchaProvider(id, body.Token, http.Connection.RemoteIpAddress?.ToString()), ct).ToHttpResult());
    }
}
