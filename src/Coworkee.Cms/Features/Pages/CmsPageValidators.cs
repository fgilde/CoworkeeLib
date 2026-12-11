using System.Globalization;
using Coworkee.Cms.Domain;
using Coworkee.Contracts.Cms;
using Coworkee.Contracts.Navigation;
using Coworkee.Contracts.Net;
using Coworkee.Core.Security;
using Coworkee.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.Cms.Features.Pages;

internal sealed class SaveCmsPageValidator : AbstractValidator<SaveCmsPageRequest>
{
    public SaveCmsPageValidator()
    {
        // every message an own text: the client translates it (ProblemTextHandler); FluentValidation's own messages name the property in English
        RuleFor(p => p.Slug).Cascade(CascadeMode.Stop).NotEmpty().WithMessage("Enter the address of the page.").MaximumLength(SaveCmsPageRequest.SlugLength).WithMessage("The address is too long.")
            .Matches(SaveCmsPageRequest.SlugPattern).WithMessage("Use lower-case letters, digits and hyphens, with a slash between parts (e.g. help/getting-started).");
        RuleFor(p => p.Title).NotEmpty().WithMessage("Enter a title.").MaximumLength(SaveCmsPageRequest.TitleLength).WithMessage("The title is too long.");
        RuleFor(p => p.Format).IsInEnum().WithMessage("Choose Markdown or HTML.");
        RuleFor(p => p.Content).NotNull().WithMessage("The content is missing.").MaximumLength(SaveCmsPageRequest.ContentLength).WithMessage("The content is too long.");
        RuleFor(p => p.Icon).MaximumLength(SaveCmsPageRequest.IconLength).WithMessage("The icon is too long.")
            .Must(IconMarkup.IsPlain).When(p => !string.IsNullOrWhiteSpace(p.Icon)).WithMessage("Use an icon name or plain SVG shapes.");

        // required: a partial update (e.g. by the assistant) must not widen a restricted page
        RuleFor(p => p.Access).NotNull().WithMessage("Choose who may open the page.").IsInEnum().WithMessage("Choose who may open the page.");
        RuleFor(p => p.RoleIds).NotEmpty().When(p => p.Access == CmsAccess.Roles).WithMessage("Choose the roles that may open the page.");
        RuleFor(p => p.GroupIds).NotEmpty().When(p => p.Access == CmsAccess.Groups).WithMessage("Choose the groups that may open the page.");
        RuleFor(p => p.RoleIds).Must(r => r is null || r.Count <= SaveCmsPageRequest.MaxRoles).WithMessage($"At most {SaveCmsPageRequest.MaxRoles} roles.");
        RuleFor(p => p.GroupIds).Must(g => g is null || g.Count <= SaveCmsPageRequest.MaxGroups).WithMessage($"At most {SaveCmsPageRequest.MaxGroups} groups.");

        RuleFor(p => p.AllowedIpRanges).Must(r => r is null || r.Count <= SaveCmsPageRequest.MaxAllowedIpRanges)
            .WithMessage($"At most {SaveCmsPageRequest.MaxAllowedIpRanges} IP ranges.");
        RuleForEach(p => p.AllowedIpRanges).Must(r => r?.Length <= SaveCmsPageRequest.AllowedEntryLength && IpRange.TryParse(r, out _))
            .WithMessage("Enter IP addresses or ranges such as 203.0.113.0/24, one per line.");
        RuleFor(p => p.AllowedDomains).Must(d => d is null || d.Count <= SaveCmsPageRequest.MaxAllowedDomains)
            .WithMessage($"At most {SaveCmsPageRequest.MaxAllowedDomains} domains.");
        RuleForEach(p => p.AllowedDomains).Must(SaveCmsPageRequest.IsDomain)
            .WithMessage("Enter host names such as tracking.example.com, without https:// or a path, one per line.");

        RuleFor(p => p.Translations).Must(t => t is null || t.Count <= SaveCmsPageRequest.MaxTranslations)
            .WithMessage($"At most {SaveCmsPageRequest.MaxTranslations} translations.");
        RuleFor(p => p.Translations).Must(t => t is null || t.Where(x => IsCulture(x?.Culture)).DistinctBy(x => CultureName(x.Culture)).Count() == t.Count(x => IsCulture(x?.Culture)))
            .WithMessage("Each language can have one translation only.");
        RuleForEach(p => p.Translations).NotNull().WithMessage("The content is missing.").ChildRules(translation =>
        {
            translation.RuleFor(t => t.Culture).Must(IsCulture).WithMessage("Choose a known language for each translation.");
            translation.RuleFor(t => t.Title).MaximumLength(SaveCmsPageRequest.TitleLength).WithMessage("The title is too long.");
            translation.RuleFor(t => t.Content).NotNull().WithMessage("The content is missing.").MaximumLength(SaveCmsPageRequest.ContentLength).WithMessage("The content is too long.");
        });
    }

    /// <summary>A culture .NET knows (<c>de</c>, <c>de-CH</c>), not the invariant one, of at most <see cref="CmsPageTranslationDto.CultureLength"/> characters.</summary>
    internal static bool IsCulture(string? culture)
    {
        if (string.IsNullOrWhiteSpace(culture) || culture.Trim().Length > CmsPageTranslationDto.CultureLength)
        {
            return false;
        }

        try
        {
            return CultureInfo.GetCultureInfo(culture.Trim(), predefinedOnly: true).Name.Length > 0;
        }
        catch (CultureNotFoundException)
        {
            return false;
        }
    }

    private static string CultureName(string culture) => CultureInfo.GetCultureInfo(culture.Trim()).Name;

    internal const string SlugTaken = "Another page already uses this address.";

    /// <summary>No other page of the tenant (the query filter) has the slug.</summary>
    internal static async Task<bool> SlugFreeAsync(CoworkeeDbContext db, string slug, Guid? pageId, CancellationToken cancellationToken) =>
        !await db.Set<CmsPage>().AnyAsync(p => p.Slug == slug && p.Id != pageId, cancellationToken);

    internal const string AnonymousSlugTaken = "A page of another tenant already uses this address for everybody.";

    /// <summary>Signed-out visitors have no tenant, so no page of another tenant (query filter off) may already be anonymous under the slug.</summary>
    internal static async Task<bool> AnonymousSlugFreeAsync(CoworkeeDbContext db, ICurrentUser currentUser, SaveCmsPageRequest page, CancellationToken cancellationToken) =>
        page.Access != CmsAccess.Anonymous
        || !await db.Set<CmsPage>().IgnoreQueryFilters().AnyAsync(p => p.Slug == page.Slug && p.Access == CmsAccess.Anonymous && p.TenantId != currentUser.TenantId, cancellationToken);
}

internal sealed class CreateCmsPageValidator : AbstractValidator<CreateCmsPageCommand>
{
    public CreateCmsPageValidator(CoworkeeDbContext db, ICurrentUser currentUser)
    {
        RuleFor(c => c.Page).SetValidator(new SaveCmsPageValidator());
        RuleFor(c => c.Page.Slug).MustAsync((slug, ct) => SaveCmsPageValidator.SlugFreeAsync(db, slug, null, ct)).WithMessage(SaveCmsPageValidator.SlugTaken);
        RuleFor(c => c.Page.Slug).MustAsync((command, _, ct) => SaveCmsPageValidator.AnonymousSlugFreeAsync(db, currentUser, command.Page, ct)).WithMessage(SaveCmsPageValidator.AnonymousSlugTaken);
    }
}

internal sealed class UpdateCmsPageValidator : AbstractValidator<UpdateCmsPageCommand>
{
    public UpdateCmsPageValidator(CoworkeeDbContext db, ICurrentUser currentUser)
    {
        RuleFor(c => c.Page).SetValidator(new SaveCmsPageValidator());
        RuleFor(c => c.Page.Slug).MustAsync((command, slug, ct) => SaveCmsPageValidator.SlugFreeAsync(db, slug, command.Id, ct)).WithMessage(SaveCmsPageValidator.SlugTaken);
        RuleFor(c => c.Page.Slug).MustAsync((command, _, ct) => SaveCmsPageValidator.AnonymousSlugFreeAsync(db, currentUser, command.Page, ct)).WithMessage(SaveCmsPageValidator.AnonymousSlugTaken);
    }
}

internal sealed class PreviewCmsPageValidator : AbstractValidator<PreviewCmsPageQuery>
{
    public PreviewCmsPageValidator()
    {
        RuleFor(p => p.Format).IsInEnum().WithMessage("Choose Markdown or HTML.");
        RuleFor(p => p.Content).NotNull().WithMessage("The content is missing.").MaximumLength(SaveCmsPageRequest.ContentLength).WithMessage("The content is too long.");
    }
}

internal sealed class GetCmsPageBySlugValidator : AbstractValidator<GetCmsPageBySlugQuery>
{
    public GetCmsPageBySlugValidator() => RuleFor(q => q.Slug).MaximumLength(SaveCmsPageRequest.SlugLength).WithMessage("The address is too long.");
}
