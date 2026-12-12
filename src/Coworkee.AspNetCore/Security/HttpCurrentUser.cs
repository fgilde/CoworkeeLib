using System.Security.Claims;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Security;
using Microsoft.AspNetCore.Http;

namespace Coworkee.AspNetCore.Security;

public sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public Guid? UserId => CurrentUserScope.Current is { } ambient
        ? ambient.UserId
        : ServiceClient is null ? ParseGuid(Principal?.FindFirstValue("sub") ?? Principal?.FindFirstValue(ClaimTypes.NameIdentifier)) : null;

    public Guid? TenantId => CurrentUserScope.Current is { } ambient ? ambient.TenantId : ParseGuid(Principal?.FindFirstValue("tenant"));

    public bool IsAuthenticated => CurrentUserScope.Current?.IsAuthenticated ?? Principal?.Identity?.IsAuthenticated == true;

    public IReadOnlyCollection<string> Roles => CurrentUserScope.Current?.Roles
        ?? Principal?.Claims.Where(c => c.Type is "role" or ClaimTypes.Role).Select(c => c.Value).ToArray()
        ?? [];

    public string? ClientId => CurrentUserScope.Current is { } ambient ? ambient.ClientId : ServiceClient;

    public IReadOnlyCollection<string> ClientPermissions => CurrentUserScope.Current is { } ambient
        ? ambient.ClientPermissions
        : ServiceClient is null ? [] : Principal!.FindAll("permission").Select(c => c.Value).ToArray();

    // read from the request even inside an ambient user scope: code acting for the caller must not shed the key's limits; without the request (a
    // shared load that outlives it) from the caller captured for it
    public Guid? ApiKeyId => RequestKey ?? CurrentUserScope.Current?.ApiKeyId;

    // a key without scopes grants nothing, never everything
    public IReadOnlyCollection<string>? PermissionScopes => RequestKey is not null
        ? Principal!.FindAll(ApiKeyDefaults.ScopeClaim).Select(c => c.Value).ToArray()
        : CurrentUserScope.Current is { ApiKeyId: not null } ambient ? ambient.PermissionScopes ?? [] : null;

    public bool IsPublishableKey => RequestKey is not null
        ? Principal!.FindFirstValue(ApiKeyDefaults.KindClaim) == nameof(ApiKeyKind.Publishable)
        : CurrentUserScope.Current is { ApiKeyId: not null, IsPublishableKey: true };

    public bool IsInteractive => CurrentUserScope.Current?.IsInteractive == true || (accessor.HttpContext is not null && ApiKeyId is null && ClientId is null);

    private Guid? RequestKey => ParseGuid(Principal?.FindFirstValue(ApiKeyDefaults.IdClaim));

    public Guid? ImpersonatorId => CurrentUserScope.Current is { } ambient ? ambient.ImpersonatorId : ParseGuid(Principal?.FindFirstValue(ImpersonationClaims.Impersonator));

    // the request's own sign-in only: code acting as someone else inside an ambient scope has no sign-in time
    public DateTimeOffset? AuthenticatedAt => CurrentUserScope.Current is null
        && long.TryParse(Principal?.FindFirstValue("auth_time"), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var seconds)
            ? DateTimeOffset.FromUnixTimeSeconds(seconds) : null;

    // tokens of the client credentials grant name the client as subject
    private string? ServiceClient => Principal?.FindFirstValue("client_id") is { } client && Principal.FindFirstValue("sub") == client ? client : null;

    private static Guid? ParseGuid(string? value) => Guid.TryParse(value, out var id) ? id : null;
}
