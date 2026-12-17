using Microsoft.Extensions.Caching.Hybrid;

namespace Coworkee.Identity.Permissions;

// ponytail: any grant/role/group change invalidates every cached permission set; per-user tags when write volume matters
public sealed class PermissionCache(HybridCache cache)
{
    internal const string Tag = "coworkee:permissions";

    public Task InvalidateAsync(CancellationToken cancellationToken) => cache.RemoveByTagAsync(Tag, cancellationToken).AsTask();

    /// <summary>
    /// Drops the cached permissions of one user (with and without the active role), here and, with Redis, in the other instances: the next check
    /// reads them from the database. For a check that must not trust a cache filled before another process changed the grants.
    /// </summary>
    public Task InvalidateUserAsync(Guid? tenantId, Guid userId, CancellationToken cancellationToken) =>
        cache.RemoveAsync([UserKey(tenantId, userId, narrow: false), UserKey(tenantId, userId, narrow: true)], cancellationToken).AsTask();

    internal static string UserKey(Guid? tenantId, Guid userId, bool narrow) => $"coworkee:permissions:{tenantId}:{userId}:{(narrow ? "active" : "all")}";
}
