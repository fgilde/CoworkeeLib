namespace Coworkee.Contracts.Cms;

/// <param name="Html">The sanitized HTML rendered from <paramref name="Content"/>.</param>
/// <param name="Version">The number of the latest version.</param>
/// <param name="AllowedIpRanges">See <see cref="SaveCmsPageRequest.AllowedIpRanges"/>; empty is any address.</param>
/// <param name="AllowedDomains">See <see cref="SaveCmsPageRequest.AllowedDomains"/>; empty is any host.</param>
/// <param name="FullWidth">See <see cref="SaveCmsPageRequest.FullWidth"/>.</param>
/// <param name="Translations">The page in other languages, with their HTML; see <see cref="SaveCmsPageRequest.Translations"/>.</param>
public sealed record CmsPageDto(
    Guid Id,
    string Slug,
    string Title,
    CmsFormat Format,
    string Content,
    string Html,
    string? Icon,
    bool WithLayout,
    CmsAccess Access,
    IReadOnlyList<Guid> RoleIds,
    IReadOnlyList<Guid> GroupIds,
    bool InFooter,
    int FooterOrder,
    int Version,
    DateTimeOffset? ModifiedAt,
    IReadOnlyList<string>? AllowedIpRanges = null,
    IReadOnlyList<string>? AllowedDomains = null,
    IReadOnlyList<CmsPageTranslationDto>? Translations = null,
    bool FullWidth = false);
