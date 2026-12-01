namespace Coworkee.Contracts.Cms;

/// <summary>A page the caller may open, for navigation, header and footer.</summary>
public sealed record CmsVisiblePageDto(Guid Id, string Slug, string Title, string? Icon, bool InFooter, int FooterOrder, CmsAccess Access);
