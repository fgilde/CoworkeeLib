using Coworkee.Application.Messaging;
using Coworkee.AspNetCore.Http;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Monitoring;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Net.Http.Headers;

namespace Coworkee.Features.Monitoring;

/// <summary>
/// <c>/api/v1/admin/environment</c>: the listing and one value. Out of the request log, never cached; a 401 names the step-up
/// (<see cref="StepUp.Challenge"/>), so the BFF keeps the session and the page asks for a fresh sign-in.
/// </summary>
internal static class EnvironmentEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var environment = app.MapCoworkeeApi("/api/v1/admin/environment").WithTags("Environment").RequireAuthorization().SkipRequestLog();
        environment.AddEndpointFilter(async (context, next) =>
        {
            var response = context.HttpContext.Response;
            response.OnStarting(() =>
            {
                response.Headers.CacheControl = "no-store";
                if (response.StatusCode == StatusCodes.Status401Unauthorized)
                {
                    response.Headers[HeaderNames.WWWAuthenticate] = StepUp.Challenge;
                }

                return Task.CompletedTask;
            });
            return await next(context);
        });
        environment.MapGet("/", (IDispatcher d, CancellationToken ct) => d.SendAsync(new GetEnvironment(), ct).ToHttpResult());
        environment.MapPost("/{resource}/value", (string resource, EnvironmentValueRequest body, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new GetEnvironmentValue(resource, body.Kind, body.Name, body.Purpose), ct).ToHttpResult());
    }
}
