namespace Coworkee.Contracts.Cms;

/// <param name="Html">The sanitized HTML rendered from <paramref name="Content"/>.</param>
/// <param name="Version">The number of the latest version.</param>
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
    DateTimeOffset? ModifiedAt);
