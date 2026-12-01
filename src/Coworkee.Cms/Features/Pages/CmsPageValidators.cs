using Coworkee.Cms.Domain;
using Coworkee.Contracts.Cms;
using Coworkee.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.Cms.Features.Pages;

internal sealed class SaveCmsPageValidator : AbstractValidator<SaveCmsPageRequest>
{
    public SaveCmsPageValidator()
    {
        RuleFor(p => p.Slug).NotEmpty().MaximumLength(SaveCmsPageRequest.SlugLength).Matches(SaveCmsPageRequest.SlugPattern)
            .WithMessage("Use lower-case letters, digits and hyphens, with a slash between parts (e.g. help/getting-started).");
        RuleFor(p => p.Title).NotEmpty().MaximumLength(SaveCmsPageRequest.TitleLength);
        RuleFor(p => p.Format).IsInEnum();
        RuleFor(p => p.Content).NotNull().MaximumLength(SaveCmsPageRequest.ContentLength);
        RuleFor(p => p.Icon).MaximumLength(SaveCmsPageRequest.IconLength);
        RuleFor(p => p.Access).IsInEnum();
        RuleFor(p => p.RoleIds).NotEmpty().When(p => p.Access == CmsAccess.Roles).WithMessage("Choose the roles that may open the page.");
        RuleFor(p => p.GroupIds).NotEmpty().When(p => p.Access == CmsAccess.Groups).WithMessage("Choose the groups that may open the page.");
        RuleFor(p => p.RoleIds).Must(r => r is null || r.Count <= SaveCmsPageRequest.MaxRoles).WithMessage($"At most {SaveCmsPageRequest.MaxRoles} roles.");
        RuleFor(p => p.GroupIds).Must(g => g is null || g.Count <= SaveCmsPageRequest.MaxGroups).WithMessage($"At most {SaveCmsPageRequest.MaxGroups} groups.");
    }

    internal const string SlugTaken = "Another page already uses this address.";

    /// <summary>No other page of the tenant (the query filter) has the slug.</summary>
    internal static async Task<bool> SlugFreeAsync(CoworkeeDbContext db, string slug, Guid? pageId, CancellationToken cancellationToken) =>
        !await db.Set<CmsPage>().AnyAsync(p => p.Slug == slug && p.Id != pageId, cancellationToken);

    internal const string AnonymousSlugTaken = "Another page of any organisation already uses this address for everybody.";

    /// <summary>Signed-out visitors have no tenant, so no page of any tenant (query filter off) may already be anonymous under the slug.</summary>
    internal static async Task<bool> AnonymousSlugFreeAsync(CoworkeeDbContext db, SaveCmsPageRequest page, Guid? pageId, CancellationToken cancellationToken) =>
        page.Access != CmsAccess.Anonymous
        || !await db.Set<CmsPage>().IgnoreQueryFilters().AnyAsync(p => p.Slug == page.Slug && p.Access == CmsAccess.Anonymous && p.Id != pageId, cancellationToken);
}

internal sealed class CreateCmsPageValidator : AbstractValidator<CreateCmsPageCommand>
{
    public CreateCmsPageValidator(CoworkeeDbContext db)
    {
        RuleFor(c => c.Page).SetValidator(new SaveCmsPageValidator());
        RuleFor(c => c.Page.Slug).MustAsync((slug, ct) => SaveCmsPageValidator.SlugFreeAsync(db, slug, null, ct)).WithMessage(SaveCmsPageValidator.SlugTaken);
        RuleFor(c => c.Page).MustAsync((page, ct) => SaveCmsPageValidator.AnonymousSlugFreeAsync(db, page, null, ct)).WithName("Slug").WithMessage(SaveCmsPageValidator.AnonymousSlugTaken);
    }
}

internal sealed class UpdateCmsPageValidator : AbstractValidator<UpdateCmsPageCommand>
{
    public UpdateCmsPageValidator(CoworkeeDbContext db)
    {
        RuleFor(c => c.Page).SetValidator(new SaveCmsPageValidator());
        RuleFor(c => c.Page.Slug).MustAsync((command, slug, ct) => SaveCmsPageValidator.SlugFreeAsync(db, slug, command.Id, ct)).WithMessage(SaveCmsPageValidator.SlugTaken);
        RuleFor(c => c.Page).MustAsync((command, page, ct) => SaveCmsPageValidator.AnonymousSlugFreeAsync(db, page, command.Id, ct)).WithName("Slug").WithMessage(SaveCmsPageValidator.AnonymousSlugTaken);
    }
}

internal sealed class PreviewCmsPageValidator : AbstractValidator<PreviewCmsPageQuery>
{
    public PreviewCmsPageValidator()
    {
        RuleFor(p => p.Format).IsInEnum();
        RuleFor(p => p.Content).NotNull().MaximumLength(SaveCmsPageRequest.ContentLength);
    }
}
