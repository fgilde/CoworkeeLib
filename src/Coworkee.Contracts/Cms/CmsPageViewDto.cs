namespace Coworkee.Contracts.Cms;

/// <summary>A page as a visitor opens it, in the caller's language (Accept-Language) when it has a translation for it.</summary>
/// <param name="Html">The sanitized HTML rendered from the page's source.</param>
/// <param name="WithLayout">False shows only the content: no app bar, navigation or footer.</param>
/// <param name="Culture">The language of the translation shown; null for the page's own content.</param>
/// <param name="FullWidth">The content uses the whole width of the window instead of a readable column.</param>
public sealed record CmsPageViewDto(Guid Id, string Slug, string Title, string Html, bool WithLayout, int Version, string? Culture = null, bool FullWidth = false);
