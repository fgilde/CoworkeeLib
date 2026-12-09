using Coworkee.Application.Messaging;
using Coworkee.Cms.Domain;
using Coworkee.Contracts.Cms;
using Coworkee.Core.Results;
using Coworkee.Core.Security;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.Cms.Features.Pages;

/// <summary>The visitor side of pages. Signed out: the anonymous pages of every tenant (their addresses are unique across tenants). Signed in: the tenant's pages by access.</summary>
internal sealed class CmsVisitorHandlers(CoworkeeDbContext db, ICurrentUser currentUser, CmsAccessService access, ITenantDirectory tenants)
    : IHandler<GetCmsPageBySlugQuery, Result<CmsPageViewDto>>,
      IHandler<GetVisibleCmsPagesQuery, Result<IReadOnlyList<CmsVisiblePageDto>>>
{
    private static readonly Error NotFound = Error.NotFound("cms.not_found", "The page does not exist.");

    public async Task<Result<CmsPageViewDto>> HandleAsync(GetCmsPageBySlugQuery query, CancellationToken cancellationToken)
    {
        var pages = await VisibleAsync(cancellationToken);
        var page = await pages.AsNoTracking().Where(p => p.Slug == query.Slug)
            .Select(p => new { View = new CmsPageViewDto(p.Id, p.Slug, p.Title, p.RenderedHtml, p.WithLayout, p.Version), p.AllowedIpRanges, p.AllowedDomains })
            .FirstOrDefaultAsync(cancellationToken);
        // outside its IP ranges or domains the page does not exist, as for a page the caller may not see
        return page is null || !access.Admits(page.AllowedIpRanges, page.AllowedDomains) ? NotFound : page.View;
    }

    // the navigation, the header and the footer read this list: a page outside its IP ranges or domains is left out there too
    public async Task<Result<IReadOnlyList<CmsVisiblePageDto>>> HandleAsync(GetVisibleCmsPagesQuery query, CancellationToken cancellationToken) =>
        (await (await VisibleAsync(cancellationToken)).AsNoTracking()
            .OrderBy(p => p.FooterOrder).ThenBy(p => p.Title).ThenBy(p => p.Slug)
            .Select(p => new { Page = new CmsVisiblePageDto(p.Id, p.Slug, p.Title, p.Icon, p.InFooter, p.FooterOrder, p.Access), p.AllowedIpRanges, p.AllowedDomains })
            .ToListAsync(cancellationToken))
            .Where(p => access.Admits(p.AllowedIpRanges, p.AllowedDomains))
            .Select(p => p.Page)
            .ToList();

    // signed out there is no tenant, so the tenant filter would hide everything; the access rule keeps only anonymous pages, and only those of active tenants
    private async Task<IQueryable<CmsPage>> VisibleAsync(CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not null)
        {
            return await access.VisibleAsync(db.Set<CmsPage>(), cancellationToken);
        }

        var active = await tenants.GetActiveTenantIdsAsync(cancellationToken);
        return await access.VisibleAsync(db.Set<CmsPage>().IgnoreQueryFilters().Where(p => active.Contains(p.TenantId)), cancellationToken);
    }
}
