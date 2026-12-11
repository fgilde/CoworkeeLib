namespace Coworkee.Contracts.Cms;

/// <summary>A page's title and content in one language; it has the page's format. Languages without one show the page's own title and content.</summary>
/// <param name="Culture">The language, e.g. <c>de</c> or <c>de-CH</c>; a visitor in <c>de-AT</c> gets <c>de</c> when there is no <c>de-AT</c>.</param>
/// <param name="Title">The title in the language; empty shows the page's own title.</param>
/// <param name="Html">The sanitized HTML of <paramref name="Content"/> in answers; ignored in requests.</param>
public sealed record CmsPageTranslationDto(string Culture, string Title, string Content, string? Html = null)
{
    /// <summary>Room for a culture name such as <c>zh-Hant-TW</c>.</summary>
    public const int CultureLength = 20;
}
