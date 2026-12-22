using System.Security.Claims;
using System.Text.Encodings.Web;
using Coworkee.AspNetCore.Http;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Net;
using Coworkee.Contracts.Widgets;
using Coworkee.Identity.Domain;
using Coworkee.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Coworkee.Identity.ApiKeys;

/// <summary>
/// Signs the owner of a valid key in. The key is looked up on every request, so revoking, expiry and deactivating the user apply at once;
/// the principal carries the key's scopes, which <see cref="Permissions.PermissionChecker"/> intersects with the user's current permissions.
/// A key with allowed IP ranges works only from them (the client behind trusted proxies); a publishable key only from its origins or this host.
/// </summary>
internal sealed class ApiKeyAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder, TimeProvider clock)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    private static readonly TimeSpan UsageResolution = TimeSpan.FromMinutes(1);

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var secret = Request.Headers[ApiKeyDefaults.Header].ToString() is { Length: > 0 } header
            ? header.Trim()
            : Request.Headers.Authorization.ToString() is var authorization && authorization.StartsWith("Bearer ", StringComparison.Ordinal) ? authorization[7..].Trim() : string.Empty;
        if (!(secret.StartsWith(ApiKeyDefaults.Prefix, StringComparison.Ordinal) || secret.StartsWith(ApiKeyDefaults.PublishablePrefix, StringComparison.Ordinal)) || secret.Length > 200)
        {
            return AuthenticateResult.Fail("Not an API key.");
        }

        var hash = ApiKeySecret.Hash(secret);
        var db = Context.RequestServices.GetRequiredService<CoworkeeDbContext>();
        var now = clock.GetUtcNow();
        var keys = db.Set<ApiKey>().IgnoreQueryFilters([CoworkeeDbContext.TenantFilter]);
        var found = await (from key in keys
                           join user in db.Set<User>() on key.UserId equals user.Id
                           join tenant in db.Set<Tenant>() on key.TenantId equals tenant.Id
                           where key.SecretHash == hash
                           select new
                           {
                               key.Id, key.SecretHash, key.TenantId, key.UserId, key.Scopes, key.ExpiresAt, key.RevokedAt, key.LastUsedAt, key.Kind, key.Origins,
                               key.AllowedIpRanges, key.GroupIds,
                               user.UserName, user.Email, user.IsActive, user.LockoutEnd, UserTenantId = user.TenantId, TenantActive = tenant.IsActive,
                           }).SingleOrDefaultAsync(Context.RequestAborted);
        if (found is null
            || !ApiKeySecret.Matches(hash, found.SecretHash)
            || found.RevokedAt is not null
            || found.ExpiresAt <= now
            || !found.IsActive
            || found.LockoutEnd > now
            || !found.TenantActive
            || found.UserTenantId != found.TenantId)
        {
            Logger.LogInformation("Rejected an API key starting with {Prefix}", secret[..Math.Min(secret.Length, 10)]);
            return AuthenticateResult.Fail("The API key is invalid, expired or revoked.");
        }

        var client = RequestOrigin.ClientAddress(Context);
        // a stored entry that does not read (edited by hand) admits nobody instead of failing the request
        if (found.AllowedIpRanges.Count > 0 && !found.AllowedIpRanges.Any(text => IpRange.TryParse(text, out var range) && range.Contains(client)))
        {
            Logger.LogInformation("Refused API key {KeyId} from {Address}", found.Id, client);
            return AuthenticateResult.Fail("This key is not allowed from this address.");
        }

        // restricted to groups its user reaches none of (gone, or he left them): it would reach nothing, and an empty restriction must never read as none
        if (found.GroupIds.Count > 0 && !await ReachesGroupsAsync(found.UserId, found.TenantId, found.Id, found.Scopes))
        {
            Logger.LogInformation("Refused API key {KeyId}: its user reaches none of its groups", found.Id);
            return AuthenticateResult.Fail("The user of this key reaches none of the groups it is restricted to.");
        }

        if (found.Kind == ApiKeyKind.Publishable && !FromAllowedOrigin(found.Origins))
        {
            Logger.LogInformation("Refused publishable key {KeyId} from another origin", found.Id);
            return AuthenticateResult.Fail("This key is not allowed from this origin.");
        }

        if (found.Kind == ApiKeyKind.Publishable && !PublishableKeyEndpoints.Reaches(Context))
        {
            Logger.LogInformation("Refused publishable key {KeyId} on {Path}", found.Id, Request.Path);
            return AuthenticateResult.Fail("This key does not work here.");
        }

        if (found.LastUsedAt is null || found.LastUsedAt < now - UsageResolution)
        {
            var ip = client?.ToString();
            await keys.Where(k => k.Id == found.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(k => k.LastUsedAt, now).SetProperty(k => k.LastUsedIp, ip), Context.RequestAborted);
        }

        // the first use of a day is enough for the security log; every request is in the request log
        if (found.LastUsedAt is not { } last || last.UtcDateTime.Date != now.UtcDateTime.Date)
        {
            await Context.RequestServices.GetRequiredService<Application.Auditing.ISecurityLog>().WriteAsync(
                new Application.Auditing.SecurityLogEntry(Contracts.Auditing.SecurityActions.ApiKeyUsed, found.UserId, found.TenantId, Details: new { apiKeyId = found.Id }),
                Context.RequestAborted);
        }

        List<Claim> claims =
        [
            new("sub", found.UserId.ToString()),
            new("tenant", found.TenantId.ToString()),
            new("name", found.UserName ?? string.Empty),
            new(ApiKeyDefaults.IdClaim, found.Id.ToString()),
            new(ApiKeyDefaults.KindClaim, found.Kind.ToString()),
            .. found.Scopes.Select(s => new Claim(ApiKeyDefaults.ScopeClaim, s)),
        ];
        if (found.Email is { } email)
        {
            claims.Add(new Claim("email", email));
        }

        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, ApiKeyDefaults.Scheme, "name", "role"));
        return AuthenticateResult.Success(new AuthenticationTicket(principal, ApiKeyDefaults.Scheme));
    }

    // the restriction as the request will see it (IGroupScope as the key's user, with the key's scopes); read once, the request reuses it
    private async Task<bool> ReachesGroupsAsync(Guid userId, Guid tenantId, Guid keyId, List<string> scopes)
    {
        using var acting = Core.Security.CurrentUserScope.Begin(new KeyUser(userId, tenantId, keyId, scopes));
        try
        {
            return Context.RequestServices.GetService<Application.Groups.IGroupScope>() is not { } scope
                || await scope.RestrictionAsync(Context.RequestAborted) is { Count: > 0 };
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    private sealed record KeyUser(Guid? UserId, Guid? TenantId, Guid? ApiKeyId, IReadOnlyCollection<string>? PermissionScopes) : Core.Security.ICurrentUser
    {
        public bool IsAuthenticated => true;

        public IReadOnlyCollection<string> Roles => [];
    }

    // the page's origin: Origin, else the origin of Referer (same-origin GETs send no Origin); none fails. Pages of the API's own origin (scheme, host and port as the
    // visitor asked for them, behind trusted proxies too) may use the key too.
    // ponytail: headers a browser sets, not proof: a script outside a browser sends any; the key is public anyway, its scopes are the limit
    private bool FromAllowedOrigin(List<string> origins)
    {
        var origin = WidgetOrigin.Normalize(Request.Headers.Origin.ToString() is { Length: > 0 } header ? header : Request.Headers.Referer.ToString());
        return origin is not null && (origins.Contains(origin, StringComparer.Ordinal) || RequestOrigin.IsRequestOrigin(Context, origin, comparePort: true));
    }
}
