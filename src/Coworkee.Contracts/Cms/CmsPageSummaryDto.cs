namespace Coworkee.Contracts.Cms;

public sealed record CmsPageSummaryDto(
    Guid Id,
    string Slug,
    string Title,
    CmsFormat Format,
    string? Icon,
    bool WithLayout,
    CmsAccess Access,
    bool InFooter,
    int FooterOrder,
    int Version,
    DateTimeOffset? ModifiedAt);
