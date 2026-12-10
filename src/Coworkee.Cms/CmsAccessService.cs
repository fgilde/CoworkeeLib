using System.Linq.Expressions;
using Coworkee.Application.Authorization;
using Coworkee.Application.Groups;
using Coworkee.AspNetCore.Http;
using Coworkee.Cms.Domain;
using Coworkee.Contracts.Cms;
using Coworkee.Contracts.Net;
using Coworkee.Core.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.Cms;

/// <summary>
/// Which pages the caller may open: signed out only <see cref="CmsAccess.Anonymous"/> ones; signed in also <see cref="CmsAccess.SignedIn"/> ones, those of
/// his roles and those of his active groups (the groups he is a member of and those below them, narrowed by his group selection, as report sharing).
/// A page with allowed IP ranges or domains is found only by requests from those networks and for those hosts.
/// </summary>
public sealed class CmsAccessService(ICurrentUser currentUser, IPermissionChecker permissions, IGroupScope groups, IHttpContextAccessor http)
{
    /// <summary>
    /// What <paramref name="select"/> reads of the pages of <paramref name="pages"/> the caller may open: the access rule runs in the database, the
    /// IP ranges and domains after it on the rows (the database cannot compare addresses). Every reader of pages for visitors (a page, the
    /// navigation, a search, a sitemap) goes through here, so none can skip the restrictions; each reads only the columns it needs.
    /// </summary>
    public async Task<IReadOnlyList<T>> VisibleAsync<T>(IQueryable<CmsPage> pages, Expression<Func<CmsPage, T>> select, CancellationToken cancellationToken)
    {
        var rows = await (await AccessibleAsync(pages, cancellationToken)).AsNoTracking().Select(WithRestrictions(select)).ToListAsync(cancellationToken);
        return [.. rows.Where(r => Admits(r.Ranges, r.Domains)).Select(r => r.Value)];
    }

    // p => new Restricted<T> { Value = select(p), Ranges = p.AllowedIpRanges, Domains = p.AllowedDomains }, one query
    private static Expression<Func<CmsPage, Restricted<T>>> WithRestrictions<T>(Expression<Func<CmsPage, T>> select)
    {
        var page = select.Parameters[0];
        return Expression.Lambda<Func<CmsPage, Restricted<T>>>(Expression.MemberInit(Expression.New(typeof(Restricted<T>)),
            Expression.Bind(typeof(Restricted<T>).GetProperty(nameof(Restricted<T>.Value))!, select.Body),
            Expression.Bind(typeof(Restricted<T>).GetProperty(nameof(Restricted<T>.Ranges))!, Expression.Property(page, nameof(CmsPage.AllowedIpRanges))),
            Expression.Bind(typeof(Restricted<T>).GetProperty(nameof(Restricted<T>.Domains))!, Expression.Property(page, nameof(CmsPage.AllowedDomains)))), page);
    }

    private sealed class Restricted<T>
    {
        public T Value { get; init; } = default!;

        public List<string> Ranges { get; init; } = [];

        public List<string> Domains { get; init; } = [];
    }

    private async Task<IQueryable<CmsPage>> AccessibleAsync(IQueryable<CmsPage> pages, CancellationToken cancellationToken)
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

    // the request's client address (behind trusted proxies) in one of the ranges and the host it asked for among the domains, each only when given;
    // without a request (the assistant in the background, a job) a restricted page is never found
    private bool Admits(IReadOnlyCollection<string> ranges, IReadOnlyCollection<string> domains)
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
