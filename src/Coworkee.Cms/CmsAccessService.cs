using Coworkee.Application.Authorization;
using Coworkee.Application.Groups;
using Coworkee.AspNetCore.Http;
using Coworkee.Cms.Domain;
using Coworkee.Contracts.Cms;
using Coworkee.Contracts.Net;
using Coworkee.Core.Security;
using Microsoft.AspNetCore.Http;

namespace Coworkee.Cms;

/// <summary>
/// Which pages the caller may open: signed out only <see cref="CmsAccess.Anonymous"/> ones; signed in also <see cref="CmsAccess.SignedIn"/> ones, those of
/// his roles and those of his active groups (the groups he is a member of and those below them, narrowed by his group selection, as report sharing).
/// A page with allowed IP ranges or domains is found only by requests from those networks and for those hosts (<see cref="Admits"/>).
/// </summary>
public sealed class CmsAccessService(ICurrentUser currentUser, IPermissionChecker permissions, IGroupScope groups, IHttpContextAccessor http)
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

    /// <summary>
    /// Whether the request may find a page with these restrictions: its client address (behind trusted proxies) in one of <paramref name="ranges"/>
    /// and the host it asked for among <paramref name="domains"/>, each only when given. Without a request (the assistant in the background, a job)
    /// a restricted page is never found. Apply it to the pages <see cref="VisibleAsync"/> returns, after the query: the database cannot compare
    /// addresses.
    /// </summary>
    public bool Admits(IReadOnlyCollection<string> ranges, IReadOnlyCollection<string> domains)
    {
        if (ranges.Count == 0 && domains.Count == 0)
        {
            return true;
        }

        if (http.HttpContext is not { } context)
        {
            return false;
        }

        // stored ranges were validated; one that no longer parses admits nobody
        var networks = ranges.Select(r => IpRange.TryParse(r, out var range) ? range : (IpRange?)null).OfType<IpRange>().ToList();
        return (ranges.Count == 0 || IpRange.AnyContains(networks, RequestOrigin.ClientAddress(context)))
            && (domains.Count == 0 || RequestOrigin.HostMatches(RequestOrigin.Host(context), [.. domains]));
    }
}
