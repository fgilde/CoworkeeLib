using System.Linq.Expressions;
using Coworkee.Application.Html;
using Coworkee.Application.Messaging;
using Coworkee.Cms.Domain;
using Coworkee.Cms.Rendering;
using Coworkee.Contracts.Cms;
using Coworkee.Core.Results;
using Coworkee.Core.Security;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Coworkee.Cms.Features.Pages;

/// <summary>The visitor side of pages. Signed out: the anonymous pages of every tenant (their addresses are unique across tenants). Signed in: the tenant's pages by access.</summary>
internal sealed class CmsVisitorHandlers(CoworkeeDbContext db, ICurrentUser currentUser, CmsAccessService access, ITenantDirectory tenants,
    IOptions<CustomElementOptions> elements)
    : IHandler<GetCmsPageBySlugQuery, Result<CmsPageViewDto>>,
      IHandler<GetVisibleCmsPagesQuery, Result<IReadOnlyList<CmsVisiblePageDto>>>
{
    private static readonly Error NotFound = Error.NotFound("cms.not_found", "The page does not exist.");

    public async Task<Result<CmsPageViewDto>> HandleAsync(GetCmsPageBySlugQuery query, CancellationToken cancellationToken)
    {
        // outside its IP ranges or domains the page does not exist, as for a page the caller may not see; only this page's source is read
        var page = (await VisibleAsync(p => p.Slug == query.Slug,
            p => new { p.Id, p.Slug, p.Title, p.Format, p.Content, p.RenderedHtml, p.WithLayout, p.Version }, cancellationToken)).FirstOrDefault();
        return page is null ? NotFound
            : new CmsPageViewDto(page.Id, page.Slug, page.Title, CmsRenderer.Current(page.Format, page.Content, page.RenderedHtml, elements.Value), page.WithLayout, page.Version);
    }

    // the navigation, the header and the footer read this list on every page: a page outside its IP ranges or domains is left out there too
    public async Task<Result<IReadOnlyList<CmsVisiblePageDto>>> HandleAsync(GetVisibleCmsPagesQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<CmsVisiblePageDto>>.Success(await VisibleAsync(_ => true,
            p => new CmsVisiblePageDto(p.Id, p.Slug, p.Title, p.Icon, p.InFooter, p.FooterOrder, p.Access), cancellationToken));

    // signed out there is no tenant, so the tenant filter would hide everything; the access rule keeps only anonymous pages, and only those of active tenants
    private async Task<IReadOnlyList<T>> VisibleAsync<T>(Expression<Func<CmsPage, bool>> where, Expression<Func<CmsPage, T>> select, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not null)
        {
            return await access.VisibleAsync(Ordered(db.Set<CmsPage>().Where(where)), select, cancellationToken);
        }

        var active = await tenants.GetActiveTenantIdsAsync(cancellationToken);
        return await access.VisibleAsync(Ordered(db.Set<CmsPage>().IgnoreQueryFilters().Where(p => active.Contains(p.TenantId)).Where(where)), select, cancellationToken);
    }

    // the order of the navigation and the footer
    private static IQueryable<CmsPage> Ordered(IQueryable<CmsPage> pages) => pages.OrderBy(p => p.FooterOrder).ThenBy(p => p.Title).ThenBy(p => p.Slug);
}
