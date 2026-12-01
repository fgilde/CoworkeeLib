namespace Coworkee.Contracts.Cms;

/// <summary>A page as a visitor opens it.</summary>
/// <param name="Html">The sanitized HTML rendered from the page's source.</param>
/// <param name="WithLayout">False shows only the content: no app bar, navigation or footer.</param>
public sealed record CmsPageViewDto(Guid Id, string Slug, string Title, string Html, bool WithLayout, int Version);
