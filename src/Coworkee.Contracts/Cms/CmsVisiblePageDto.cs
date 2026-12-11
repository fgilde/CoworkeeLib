namespace Coworkee.Contracts.Cms;

/// <summary>A page the caller may open, for navigation, header and footer; the title in the caller's language when the page has a translation for it.</summary>
public sealed record CmsVisiblePageDto(Guid Id, string Slug, string Title, string? Icon, bool InFooter, int FooterOrder, CmsAccess Access);
