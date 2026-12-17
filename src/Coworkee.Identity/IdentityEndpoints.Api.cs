using Coworkee.Application.Messaging;
using Coworkee.AspNetCore.Http;
using Coworkee.Contracts;
using Coworkee.Contracts.Identity;
using Coworkee.Identity.Permissions;
using Coworkee.Identity.Roles;
using Coworkee.Identity.Users;
using Coworkee.Identity.Users.Admin;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Coworkee.Identity;

internal static partial class IdentityEndpoints
{
    static partial void MapIdentityApi(RouteGroupBuilder api)
    {
        MapUsers(api);
        MapRoles(api);
        MapGrants(api);
        MapGroups(api);
        MapResourcePermissions(api);
        MapPrivacy(api);
        MapApiKeys(api);
        MapSessions(api);
        MapUserFields(api);
    }

    private static void MapUsers(RouteGroupBuilder api)
    {
        api.MapGet("/users", ([AsParameters] PageRequest page, Guid? roleId, IDispatcher d, CancellationToken ct) => d.SendAsync(new GetUsers(page, roleId), ct).ToHttpResult());
        api.MapGet("/users/granted", (string permission, Guid? groupId, [AsParameters] PageRequest page, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new Users.Lookups.GetUsersGrantedQuery(permission, groupId, page), ct).ToHttpResult());
        api.MapPost("/users/selection/count", (UserSelection body, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new Users.Selection.CountUserSelectionQuery(body), ct).ToHttpResult());
        api.MapPost("/users", (CreateUserRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new CreateUser(body), ct).ToHttpResult());
        api.MapGet("/me", (IDispatcher d, CancellationToken ct) => d.SendAsync(new GetMyProfile(), ct).ToHttpResult());
        api.MapPut("/me", (UpdateProfileRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new UpdateMyProfile(body), ct).ToHttpResult());
        api.MapPut("/me/avatar", (SetAvatarRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new Users.Profile.SetMyAvatar(body.DataUrl), ct).ToHttpResult());
        api.MapGet("/users/{id:guid}/avatar", async (Guid id, IDispatcher d, HttpResponse response, CancellationToken ct) =>
        {
            var avatar = await d.SendAsync(new Users.Profile.GetUserAvatar(id), ct);
            if (!avatar.IsSuccess)
            {
                return avatar.Error.ToProblem();
            }

            // the URL carries the version, so the picture never changes behind it
            response.Headers.CacheControl = "private, max-age=31536000, immutable";
            return Results.File(avatar.Value.Content, avatar.Value.ContentType);
        });
        api.MapPost("/users/cards", (IdListRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new Users.Profile.GetUserCards(body.Ids), ct).ToHttpResult());
        api.MapGet("/users/{id:guid}", (Guid id, IDispatcher d, CancellationToken ct) => d.SendAsync(new GetUser(id), ct).ToHttpResult());
        api.MapPost("/users/names", (IdListRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new Users.Lookups.GetUserNamesQuery(body.Ids), ct).ToHttpResult());
        api.MapPost("/users/roles", (IdListRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new Users.Lookups.GetUsersRolesQuery(body.Ids), ct).ToHttpResult());
        api.MapPost("/users/{id:guid}/unlock", (Guid id, IDispatcher d, CancellationToken ct) => d.SendAsync(new UnlockUser(id), ct).ToHttpResult());
        api.MapPost("/users/{id:guid}/lock", (Guid id, LockUserRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new LockUser(id, body.Until), ct).ToHttpResult());
        api.MapPost("/users/{id:guid}/sign-out", (Guid id, IDispatcher d, CancellationToken ct) => d.SendAsync(new SignOutUser(id), ct).ToHttpResult());
        api.MapPost("/users/{id:guid}/impersonation", (Guid id, IDispatcher d, CancellationToken ct) => d.SendAsync(new StartImpersonation(id), ct).ToHttpResult());
        api.MapPut("/users/{id:guid}", (Guid id, UpdateUserRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new UpdateUser(id, body), ct).ToHttpResult());
        api.MapGet("/users/{id:guid}/permissions", (Guid id, IDispatcher d, CancellationToken ct) => d.SendAsync(new GetEffectivePermissions(id), ct).ToHttpResult());
        api.MapGet("/users/{id:guid}/permissions/sources", (Guid id, IDispatcher d, CancellationToken ct) => d.SendAsync(new GetUserPermissions(id), ct).ToHttpResult());
        api.MapPut("/users/{id:guid}/roles", (Guid id, IdListRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new SetUserRoles(id, body.Ids), ct).ToHttpResult());
        api.MapPost("/users/{id:guid}/roles/{roleId:guid}", (Guid id, Guid roleId, IDispatcher d, CancellationToken ct) => d.SendAsync(new AddUserRole(id, roleId), ct).ToHttpResult());
        api.MapDelete("/users/{id:guid}/roles/{roleId:guid}", (Guid id, Guid roleId, IDispatcher d, CancellationToken ct) => d.SendAsync(new RemoveUserRole(id, roleId), ct).ToHttpResult());
        api.MapPut("/users/{id:guid}/groups", (Guid id, IdListRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new SetUserGroups(id, body.Ids), ct).ToHttpResult());
        api.MapPut("/users/{id:guid}/avatar", (Guid id, SetAvatarRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new SetUserAvatar(id, body.DataUrl), ct).ToHttpResult());
        api.MapPut("/users/{id:guid}/password", (Guid id, SetPasswordRequest body, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new SetUserPassword(id, body.Password, body.MustChangePassword), ct).ToHttpResult());
        api.MapPost("/users/{id:guid}/two-factor/reset", (Guid id, IDispatcher d, CancellationToken ct) => d.SendAsync(new ResetUserTwoFactor(id), ct).ToHttpResult());
        api.MapPost("/users/{id:guid}/passkeys/reset", (Guid id, IDispatcher d, CancellationToken ct) => d.SendAsync(new ResetUserPasskeys(id), ct).ToHttpResult());
        api.MapDelete("/users/{id:guid}/logins", (Guid id, string provider, string key, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new RemoveUserLogin(id, provider, key), ct).ToHttpResult());
    }

    private static void MapRoles(RouteGroupBuilder api)
    {
        api.MapGet("/roles", (IDispatcher d, CancellationToken ct) => d.SendAsync(new GetRoles(), ct).ToHttpResult());
        api.MapGet("/roles/me", (string? permission, IDispatcher d, CancellationToken ct) => d.SendAsync(new GetMyRoles(permission), ct).ToHttpResult());
        api.MapPut("/roles/me/active", (SetActiveRoleRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new SetActiveRole(body.RoleId), ct).ToHttpResult());
        api.MapPost("/roles", (RoleRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new CreateRole(body), ct).ToHttpResult());
        api.MapPut("/roles/{id:guid}", (Guid id, RoleRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new UpdateRole(id, body), ct).ToHttpResult());
        api.MapDelete("/roles/{id:guid}", (Guid id, IDispatcher d, CancellationToken ct) => d.SendAsync(new DeleteRole(id), ct).ToHttpResult());
        api.MapPost("/roles/{id:guid}/users/transfer", (Guid id, TransferRoleUsersRequest body, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new TransferRoleUsers(id, body), ct).ToHttpResult());
    }

    private static void MapGrants(RouteGroupBuilder api)
    {
        api.MapGet("/permissions/definitions", (IDispatcher d, CancellationToken ct) => d.SendAsync(new GetPermissionDefinitions(), ct).ToHttpResult());
        api.MapGet("/permissions/custom", (IDispatcher d, CancellationToken ct) => d.SendAsync(new GetCustomPermissions(), ct).ToHttpResult());
        api.MapPost("/permissions/custom", (CreateCustomPermissionRequest body, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new CreateCustomPermission(body), ct).ToHttpResult());
        api.MapPut("/permissions/custom/{name}", (string name, UpdateCustomPermissionRequest body, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new UpdateCustomPermission(name, body), ct).ToHttpResult());
        api.MapGet("/permissions/custom/{name}/usage", (string name, IDispatcher d, CancellationToken ct) => d.SendAsync(new GetCustomPermissionUsage(name), ct).ToHttpResult());
        api.MapDelete("/permissions/custom/{name}", (string name, IDispatcher d, CancellationToken ct) => d.SendAsync(new DeleteCustomPermission(name), ct).ToHttpResult());
        api.MapGet("/permissions/grants/{providerType}/{providerKey:guid}", (PermissionProviderType providerType, Guid providerKey, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new GetGrants(providerType, providerKey), ct).ToHttpResult());
        api.MapPut("/permissions/grants/{providerType}/{providerKey:guid}", (PermissionProviderType providerType, Guid providerKey, NameListRequest body, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new SetGrants(providerType, providerKey, body.Names), ct).ToHttpResult());
        api.MapPost("/permissions/grants/{providerType}/{providerKey:guid}/{name}", (PermissionProviderType providerType, Guid providerKey, string name, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new AddGrant(providerType, providerKey, name), ct).ToHttpResult());
        api.MapDelete("/permissions/grants/{providerType}/{providerKey:guid}/{name}", (PermissionProviderType providerType, Guid providerKey, string name, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new RemoveGrant(providerType, providerKey, name), ct).ToHttpResult());
    }

    static partial void MapGroups(RouteGroupBuilder api);

    static partial void MapResourcePermissions(RouteGroupBuilder api);

    static partial void MapPrivacy(RouteGroupBuilder api);

    static partial void MapApiKeys(RouteGroupBuilder api);
}
