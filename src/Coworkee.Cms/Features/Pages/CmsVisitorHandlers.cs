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
            .Select(p => new CmsPageViewDto(p.Id, p.Slug, p.Title, p.RenderedHtml, p.WithLayout, p.Version))
            .FirstOrDefaultAsync(cancellationToken);
        return page is null ? NotFound : page;
    }

    public async Task<Result<IReadOnlyList<CmsVisiblePageDto>>> HandleAsync(GetVisibleCmsPagesQuery query, CancellationToken cancellationToken) =>
        await (await VisibleAsync(cancellationToken)).AsNoTracking()
            .OrderBy(p => p.FooterOrder).ThenBy(p => p.Title).ThenBy(p => p.Slug)
            .Select(p => new CmsVisiblePageDto(p.Id, p.Slug, p.Title, p.Icon, p.InFooter, p.FooterOrder, p.Access))
            .ToListAsync(cancellationToken);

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
