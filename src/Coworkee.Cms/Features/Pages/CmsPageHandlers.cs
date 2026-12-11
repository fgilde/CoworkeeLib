using System.Globalization;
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

/// <summary>The admin side of pages: every create, update and restore renders the source and its translations and adds a version with both.</summary>
internal sealed class CmsPageHandlers(CoworkeeDbContext db, ICurrentUser currentUser, TimeProvider clock, IOptions<CustomElementOptions> elements,
    IUserDirectory? users = null)
    : IHandler<GetCmsPagesQuery, Result<IReadOnlyList<CmsPageSummaryDto>>>,
      IHandler<GetCmsPageQuery, Result<CmsPageDto>>,
      IHandler<CreateCmsPageCommand, Result<CmsPageDto>>,
      IHandler<UpdateCmsPageCommand, Result<CmsPageDto>>,
      IHandler<DeleteCmsPageCommand, Result>,
      IHandler<GetCmsPageVersionsQuery, Result<IReadOnlyList<CmsPageVersionDto>>>,
      IHandler<GetCmsPageVersionQuery, Result<CmsPageVersionDto>>,
      IHandler<RestoreCmsPageVersionCommand, Result<CmsPageDto>>,
      IHandler<PreviewCmsPageQuery, Result<string>>
{
    private static readonly Error NotFound = Error.NotFound("cms.not_found", "The page does not exist.");
    private static readonly Error VersionNotFound = Error.NotFound("cms.version_not_found", "The version does not exist.");
    private static readonly Error ChangedMeanwhile = Error.Conflict("cms.changed", SaveCmsPageRequest.ChangedMeanwhile);

    public async Task<Result<IReadOnlyList<CmsPageSummaryDto>>> HandleAsync(GetCmsPagesQuery query, CancellationToken cancellationToken) =>
        await db.Set<CmsPage>().AsNoTracking()
            .OrderBy(p => p.Slug)
            .Select(p => new CmsPageSummaryDto(p.Id, p.Slug, p.Title, p.Format, p.Icon, p.WithLayout, p.Access, p.InFooter, p.FooterOrder, p.Version, p.ModifiedAt ?? p.CreatedAt))
            .ToListAsync(cancellationToken);

    public async Task<Result<CmsPageDto>> HandleAsync(GetCmsPageQuery query, CancellationToken cancellationToken) =>
        await FindAsync(query.Id, cancellationToken) is { } page ? ToDto(page) : NotFound;

    public async Task<Result<CmsPageDto>> HandleAsync(CreateCmsPageCommand command, CancellationToken cancellationToken)
    {
        var request = command.Page;
        var page = new CmsPage
        {
            TenantId = currentUser.TenantId ?? throw new InvalidOperationException("Pages belong to a tenant."),
            Slug = request.Slug,
            Title = request.Title,
            Content = request.Content,
            RenderedHtml = string.Empty,
            // "Modified" in the admin list (the OData set) is the last save, also for a page saved once
            ModifiedAt = clock.GetUtcNow(),
            ModifiedBy = currentUser.UserId,
        };
        Apply(page, request);
        db.Add(page);
        AddVersion(page);
        await db.SaveChangesAsync(cancellationToken);
        return ToDto(page);
    }

    public async Task<Result<CmsPageDto>> HandleAsync(UpdateCmsPageCommand command, CancellationToken cancellationToken)
    {
        if (await FindAsync(command.Id, cancellationToken) is not { } page)
        {
            return NotFound;
        }

        if (command.Page.ExpectedVersion is { } expected && expected != page.Version)
        {
            return ChangedMeanwhile;
        }

        Apply(page, command.Page);
        AddVersion(page);
        return await SaveAsync(page, cancellationToken);
    }

    public async Task<Result> HandleAsync(DeleteCmsPageCommand command, CancellationToken cancellationToken)
    {
        if (await FindAsync(command.Id, cancellationToken) is not { } page)
        {
            return NotFound;
        }

        // the database removes the versions with it
        db.Remove(page);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result<IReadOnlyList<CmsPageVersionDto>>> HandleAsync(GetCmsPageVersionsQuery query, CancellationToken cancellationToken)
    {
        if (!await db.Set<CmsPage>().AnyAsync(p => p.Id == query.Id, cancellationToken))
        {
            return NotFound;
        }

        // the list shows no source: content and translations stay in the database
        var versions = await Versions(query.Id).OrderByDescending(v => v.Number)
            .Select(v => new CmsPageVersion { Number = v.Number, Title = v.Title, Format = v.Format, Content = "", CreatedAt = v.CreatedAt, CreatedBy = v.CreatedBy })
            .ToListAsync(cancellationToken);
        var names = await NamesAsync(versions, cancellationToken);
        return versions.Select(v => new CmsPageVersionDto(v.Number, v.Title, v.Format, v.CreatedAt, Name(names, v))).ToList();
    }

    public async Task<Result<CmsPageVersionDto>> HandleAsync(GetCmsPageVersionQuery query, CancellationToken cancellationToken)
    {
        if (await Versions(query.Id).FirstOrDefaultAsync(v => v.Number == query.Number, cancellationToken) is not { } version)
        {
            return VersionNotFound;
        }

        var names = await NamesAsync([version], cancellationToken);
        return new CmsPageVersionDto(version.Number, version.Title, version.Format, version.CreatedAt, Name(names, version), version.Content,
            CmsRenderer.Render(version.Format, version.Content, Elements),
            [.. (version.Translations ?? []).Select(t => new CmsPageTranslationDto(t.Culture, t.Title, t.Content, CmsRenderer.Render(version.Format, t.Content, Elements)))]);
    }

    public async Task<Result<CmsPageDto>> HandleAsync(RestoreCmsPageVersionCommand command, CancellationToken cancellationToken)
    {
        if (await FindAsync(command.Id, cancellationToken) is not { } page)
        {
            return NotFound;
        }

        if (command.ExpectedVersion is { } expected && expected != page.Version)
        {
            return ChangedMeanwhile;
        }

        if (await Versions(page.Id).FirstOrDefaultAsync(v => v.Number == command.Number, cancellationToken) is not { } version)
        {
            return VersionNotFound;
        }

        page.Title = version.Title;
        page.Format = version.Format;
        page.Content = version.Content;
        page.RenderedHtml = CmsRenderer.Render(version.Format, version.Content, Elements);
        SetTranslations(page, (version.Translations ?? []).Select(t => Translation(t.Culture, t.Title, t.Content, page.Format)));
        AddVersion(page);
        return await SaveAsync(page, cancellationToken);
    }

    public Task<Result<string>> HandleAsync(PreviewCmsPageQuery query, CancellationToken cancellationToken) =>
        Task.FromResult<Result<string>>(CmsRenderer.Render(query.Format, query.Content, Elements));

    // the web components registered now
    private CustomElementOptions Elements => elements.Value;

    private Task<CmsPage?> FindAsync(Guid id, CancellationToken cancellationToken) => db.Set<CmsPage>().FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    private IQueryable<CmsPageVersion> Versions(Guid pageId) => db.Set<CmsPageVersion>().AsNoTracking().Where(v => v.PageId == pageId);

    private void Apply(CmsPage page, SaveCmsPageRequest request)
    {
        page.Slug = request.Slug;
        page.Title = request.Title.Trim();
        page.Format = request.Format;
        page.Content = request.Content;
        page.RenderedHtml = CmsRenderer.Render(request.Format, request.Content, Elements);
        // left out (an older client, the assistant's edit) the translations stay, rendered again in case the format changed; an empty list removes them
        SetTranslations(page, (request.Translations?.Select(t => (t.Culture, t.Title, t.Content)) ?? (page.Translations ?? []).Select(t => (t.Culture, t.Title, t.Content)))
            .Select(t => Translation(t.Culture, t.Title, t.Content, page.Format)));
        page.Icon = string.IsNullOrWhiteSpace(request.Icon) ? null : request.Icon.Trim();
        page.WithLayout = request.WithLayout;
        // left out (an older client, the assistant's edit) it stays as it is
        page.FullWidth = request.FullWidth ?? page.FullWidth;
        page.Access = request.Access!.Value; // required by the validator
        page.RoleIds = request.Access == CmsAccess.Roles ? [.. (request.RoleIds ?? []).Distinct()] : [];
        page.GroupIds = request.Access == CmsAccess.Groups ? [.. (request.GroupIds ?? []).Distinct()] : [];
        page.InFooter = request.InFooter;
        page.FooterOrder = request.FooterOrder;
        // left out (null: an older client, the assistant's edit) the restrictions stay as they are; an empty list removes them
        if (request.AllowedIpRanges is { } ranges)
        {
            page.AllowedIpRanges = [.. ranges.Select(r => r.Trim()).Distinct()];
        }

        if (request.AllowedDomains is { } domains)
        {
            page.AllowedDomains = [.. domains.Select(SaveCmsPageRequest.NormalizeDomain).Distinct()];
        }
    }

    // a save over another one answers 409 through ExpectedVersion; two saves in the same instant read the same Version: the later one finds it
    // moved (a concurrency token) or its version number taken (the unique index on PageId and Number), and answers the same 409, not a 500
    private async Task<Result<CmsPageDto>> SaveAsync(CmsPage page, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException e)
        {
            if (e is not DbUpdateConcurrencyException && !await Versions(page.Id).AnyAsync(v => v.Number == page.Version, cancellationToken))
            {
                throw;
            }

            // the refused page and its version must not be saved again by a later command of the same scope (an assistant's tool chain, a batch)
            db.ChangeTracker.Clear();
            return ChangedMeanwhile;
        }

        return ToDto(page);
    }

    // the culture as .NET names it (the validator let only known ones through), so the visitor side finds it by exact name
    private static void SetTranslations(CmsPage page, IEnumerable<CmsPageTranslation> translations)
    {
        page.Translations = [.. translations];
        page.TranslatedTitles = [.. page.Translations.Select(t => new CmsPageTitle { Culture = t.Culture, Title = t.Title })];
    }

    private CmsPageTranslation Translation(string culture, string? title, string content, CmsFormat format) => new()
    {
        Culture = CultureInfo.GetCultureInfo(culture.Trim()).Name,
        Title = title?.Trim() ?? string.Empty,
        Content = content,
        RenderedHtml = CmsRenderer.Render(format, content, Elements),
    };

    private void AddVersion(CmsPage page)
    {
        page.Version++;
        db.Add(new CmsPageVersion
        {
            TenantId = page.TenantId,
            PageId = page.Id,
            Number = page.Version,
            Title = page.Title,
            Format = page.Format,
            Content = page.Content,
            Translations = [.. (page.Translations ?? []).Select(t => new CmsPageTranslation { Culture = t.Culture, Title = t.Title, Content = t.Content })],
            CreatedAt = clock.GetUtcNow(),
            CreatedBy = currentUser.UserId,
        });
    }

    private async Task<IReadOnlyDictionary<Guid, string>> NamesAsync(IReadOnlyCollection<CmsPageVersion> versions, CancellationToken cancellationToken) =>
        users is null || versions.Count == 0
            ? new Dictionary<Guid, string>()
            : await users.GetDisplayNamesAsync([.. versions.Select(v => v.CreatedBy).OfType<Guid>().Distinct()], cancellationToken);

    private static string? Name(IReadOnlyDictionary<Guid, string> names, CmsPageVersion version) =>
        version.CreatedBy is { } id ? names.GetValueOrDefault(id) : null;

    // the editor's preview starts from the source with the web components registered now, as visitors see it
    private CmsPageDto ToDto(CmsPage page) =>
        new(page.Id, page.Slug, page.Title, page.Format, page.Content, CmsRenderer.Current(page.Format, page.Content, page.RenderedHtml, Elements), page.Icon, page.WithLayout, page.Access, page.RoleIds, page.GroupIds,
            page.InFooter, page.FooterOrder, page.Version, page.ModifiedAt ?? page.CreatedAt, page.AllowedIpRanges, page.AllowedDomains,
            [.. (page.Translations ?? []).Select(t => new CmsPageTranslationDto(t.Culture, t.Title, t.Content, CmsRenderer.Current(page.Format, t.Content, t.RenderedHtml, Elements)))],
            page.FullWidth);
}
