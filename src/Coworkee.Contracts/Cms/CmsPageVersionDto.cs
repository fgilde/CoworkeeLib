namespace Coworkee.Contracts.Cms;

/// <param name="CreatedByName">The display name of the author, null when unknown.</param>
/// <param name="Content">The source; null in the list of versions.</param>
/// <param name="Html">The sanitized HTML of <paramref name="Content"/>; null in the list of versions.</param>
/// <param name="Translations">The translations the version had, with their HTML; null in the list of versions.</param>
public sealed record CmsPageVersionDto(
    int Number,
    string Title,
    CmsFormat Format,
    DateTimeOffset CreatedAt,
    string? CreatedByName,
    string? Content = null,
    string? Html = null,
    IReadOnlyList<CmsPageTranslationDto>? Translations = null);
