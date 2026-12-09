using Coworkee.Account.Captcha;
using Coworkee.AspNetCore.Http;
using Coworkee.Contracts.Captcha;
using Coworkee.Contracts.Widgets;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Widgets.Server;

/// <summary>
/// The widget captcha (<see cref="CaptchaSettings.Widgets"/>): the token comes in the header <see cref="Header"/> and is checked with the provider for the
/// visitor's address behind trusted proxies. Without a chosen captcha it passes; a refused token is a 400 problem whose <c>failure</c> is one of
/// <see cref="CaptchaFailures"/>. A chosen configuration that cannot be read refuses unless <see cref="CaptchaSettings.FailOpen"/> is on, like the sign-in.
/// </summary>
public sealed class WidgetCaptchaFilter : IEndpointFilter
{
    public const string Header = WidgetCaptchaDto.Header;

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        var result = await http.RequestServices.GetRequiredService<CaptchaVerifier>()
            .VerifyAsync(CaptchaUse.Widget, http.Request.Headers[Header].ToString(), RequestOrigin.ClientAddress(http)?.ToString(), http.RequestAborted);
        if (result.Succeeded)
        {
            return await next(context);
        }

        var title = result.Failure is CaptchaFailures.Unavailable or CaptchaFailures.Misconfigured
            ? "The security check is not available right now. Try again later."
            : "Complete the security check and try again.";
        return TypedResults.Problem(title: title, statusCode: StatusCodes.Status400BadRequest,
            extensions: new Dictionary<string, object?>(StringComparer.Ordinal) { ["code"] = "captcha_failed", ["failure"] = result.Failure });
    }
}
