using Coworkee.Application.Messaging;
using Coworkee.AspNetCore.Http;
using Coworkee.Contracts.Identity;
using Coworkee.Identity.Users.Fields;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace Coworkee.Identity;

internal static partial class IdentityEndpoints
{
    private static void MapUserFields(RouteGroupBuilder api)
    {
        var fields = api.MapGroup("/user-fields");
        fields.MapGet("/", (IDispatcher d, CancellationToken ct) => d.SendAsync(new GetUserFields(), ct).ToHttpResult());
        fields.MapGet("/admin", (IDispatcher d, CancellationToken ct) => d.SendAsync(new GetUserFieldAdmin(), ct).ToHttpResult());
        fields.MapPost("/", (UserFieldRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new CreateUserField(body), ct).ToHttpResult());
        fields.MapPut("/order", (UserFieldOrderRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new ReorderUserFields(body.Keys), ct).ToHttpResult());
        fields.MapPut("/{key}", (string key, UserFieldRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new UpdateUserField(key, body), ct).ToHttpResult());
        fields.MapDelete("/{key}/override", (string key, IDispatcher d, CancellationToken ct) => d.SendAsync(new ResetUserField(key), ct).ToHttpResult());
        fields.MapPost("/{key}/archive", (string key, IDispatcher d, CancellationToken ct) => d.SendAsync(new ArchiveUserField(key), ct).ToHttpResult());
        fields.MapPost("/{key}/restore", (string key, IDispatcher d, CancellationToken ct) => d.SendAsync(new RestoreUserField(key), ct).ToHttpResult());
        fields.MapDelete("/{key}/values", (string key, IDispatcher d, CancellationToken ct) => d.SendAsync(new DeleteUserFieldValues(key), ct).ToHttpResult());
    }
}
