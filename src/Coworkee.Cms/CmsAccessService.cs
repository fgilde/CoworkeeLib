using Coworkee.Application.Authorization;
using Coworkee.Application.Groups;
using Coworkee.Cms.Domain;
using Coworkee.Contracts.Cms;
using Coworkee.Core.Security;

namespace Coworkee.Cms;

/// <summary>
/// Which pages the caller may open: signed out only <see cref="CmsAccess.Anonymous"/> ones; signed in also <see cref="CmsAccess.SignedIn"/> ones, those of
/// his roles and those of his active groups (the groups he is a member of and those below them, narrowed by his group selection, as report sharing).
/// </summary>
public sealed class CmsAccessService(ICurrentUser currentUser, IPermissionChecker permissions, IGroupScope groups)
{
    public async Task<IQueryable<CmsPage>> VisibleAsync(IQueryable<CmsPage> pages, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is null)
        {
            return pages.Where(p => p.Access == CmsAccess.Anonymous);
        }

        var roles = (await permissions.GetRoleIdsAsync(cancellationToken)).ToList();
        var active = (await groups.ActiveAsync(cancellationToken)).ToList();
        return pages.Where(p => p.Access == CmsAccess.Anonymous
            || p.Access == CmsAccess.SignedIn
            || (p.Access == CmsAccess.Roles && p.RoleIds.Any(id => roles.Contains(id)))
            || (p.Access == CmsAccess.Groups && p.GroupIds.Any(id => active.Contains(id))));
    }
}
