using Coworkee.Core.Security;
using Coworkee.Identity.Domain;
using Coworkee.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Identity;

/// <summary>The administrators of the system tenant: users of the system tenant with the system role <see cref="SystemRoles.Admin"/>.</summary>
public static class SystemAdmins
{
    /// <summary>
    /// True when <paramref name="userId"/> belongs to the system tenant and holds the system <c>admin</c> role. Nothing an administrator
    /// can grant to someone else: no permission, the role itself. Reads past the tenant filter, so it works before a user is signed in.
    /// </summary>
    public static async Task<bool> IsSystemAdminAsync(IServiceProvider services, Guid userId, Guid tenantId, CancellationToken cancellationToken)
    {
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(null, null));
        var db = services.GetRequiredService<CoworkeeDbContext>();
        return await services.GetRequiredService<ITenantDirectory>().IsSystemTenantAsync(tenantId, cancellationToken)
               && await (from userRole in db.Set<IdentityUserRole<Guid>>()
                         join role in db.Set<Role>() on userRole.RoleId equals role.Id
                         where userRole.UserId == userId && role.IsSystem && role.Name == SystemRoles.Admin
                         select role.Id).AnyAsync(cancellationToken);
    }
}
