using Coworkee.Application.Authorization;
using Coworkee.Application.Caching;
using Coworkee.Application.Groups;
using Coworkee.Core.Security;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.AspNetCore.RateLimiting;

/// <summary>A user's role and group ids for rules with an audience: roles directly and through groups, groups with their parents (a rule for a group reaches its sub-groups).</summary>
public static class RateLimitAudience
{
    // the permission cache's tag (Coworkee.Identity PermissionCache): role, group and membership changes clear it on every instance
    private const string PermissionsTag = "coworkee:permissions";

    public static async ValueTask<IReadOnlySet<Guid>> GetAsync(IServiceProvider services, Guid? tenantId, Guid userId, CancellationToken cancellationToken) =>
        (await services.GetRequiredService<HybridCache>().GetOrCreateInScopeAsync(
            services,
            new ImpersonatedUser(userId, tenantId),
            $"coworkee:rate-limits:audience:{tenantId}:{userId}",
            LoadAsync,
            tags: [PermissionsTag],
            cancellationToken: cancellationToken)).Ids;

    private static async Task<CallerAudience> LoadAsync(IServiceProvider scope, CancellationToken cancellationToken)
    {
        var ids = new HashSet<Guid>();
        if (scope.GetService<IPermissionChecker>() is { } permissions)
        {
            ids.UnionWith(await permissions.GetRoleIdsAsync(cancellationToken));
        }

        if (scope.GetService<IGroupScope>() is { } groups)
        {
            foreach (var group in await groups.MembershipsAsync(cancellationToken))
            {
                ids.Add(group);
                ids.UnionWith((await groups.AncestorsAsync(group, cancellationToken)).Select(a => a.Id));
            }
        }

        return new CallerAudience(ids);
    }

    [System.ComponentModel.ImmutableObject(true)]
    private sealed class CallerAudience(HashSet<Guid> ids)
    {
        public IReadOnlySet<Guid> Ids { get; } = ids;
    }
}
