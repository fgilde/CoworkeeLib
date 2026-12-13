using Coworkee.Application.Messaging;
using Coworkee.AspNetCore.Http;
using Coworkee.Contracts.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Coworkee.AuthServer.External;

internal static class SignInProviderEndpoints
{
    public static void Map(WebApplication app)
    {
        var api = app.MapCoworkeeApi("/api/v1/identity/sign-in-providers").WithTags("Identity").RequireAuthorization();
        api.MapGet("/", (IDispatcher d, CancellationToken ct) => d.SendAsync(new GetSignInProviders(), ct).ToHttpResult());
        api.MapPost("/", (SignInProviderRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new CreateSignInProvider(body), ct).ToHttpResult());
        api.MapPut("/{id:guid}", (Guid id, SignInProviderRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new UpdateSignInProvider(id, body), ct).ToHttpResult());
        api.MapPut("/{id:guid}/label", (Guid id, SignInProviderLabelRequest body, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new SetSignInProviderLabel(id, body.ButtonLabel), ct).ToHttpResult());
        api.MapPut("/order", (SignInProviderOrderRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new ReorderSignInProviders(body.Ids), ct).ToHttpResult());
        api.MapDelete("/{id:guid}", (Guid id, IDispatcher d, CancellationToken ct) => d.SendAsync(new DeleteSignInProvider(id), ct).ToHttpResult());
    }
}
