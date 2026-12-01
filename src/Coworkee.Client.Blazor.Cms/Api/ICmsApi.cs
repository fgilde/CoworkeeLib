using Coworkee.Contracts.Cms;

namespace Coworkee.Client.Blazor.Cms.Api;

public interface ICmsApi
{
    /// <summary>The page at <paramref name="slug"/> (any case) as the caller may see it; null when it is missing or not visible to him.</summary>
    Task<CmsPageViewDto?> GetPageAsync(string slug, CancellationToken cancellationToken = default);

    /// <summary>The pages the caller may open (also signed out: the anonymous ones), for navigation, header and footer.</summary>
    Task<IReadOnlyList<CmsVisiblePageDto>> GetVisiblePagesAsync(CancellationToken cancellationToken = default);

    /// <summary>A page with its source, for the editor (needs Cms.Manage, as every call below).</summary>
    Task<CmsPageDto> GetPageAsync(Guid id, CancellationToken cancellationToken = default);

    Task<CmsPageDto> CreatePageAsync(SaveCmsPageRequest request, CancellationToken cancellationToken = default);

    /// <summary>Saves the page as a new version.</summary>
    Task<CmsPageDto> UpdatePageAsync(Guid id, SaveCmsPageRequest request, CancellationToken cancellationToken = default);

    /// <summary>Deletes the page with its versions.</summary>
    Task DeletePageAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>The versions of a page, newest first, without their source.</summary>
    Task<IReadOnlyList<CmsPageVersionDto>> GetVersionsAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>One version with its source and rendered HTML.</summary>
    Task<CmsPageVersionDto> GetVersionAsync(Guid id, int number, CancellationToken cancellationToken = default);

    /// <summary>Saves the content of version <paramref name="number"/> as a new version; with <paramref name="expectedVersion"/> no longer the newest one: 409.</summary>
    Task<CmsPageDto> RestoreVersionAsync(Guid id, int number, int? expectedVersion = null, CancellationToken cancellationToken = default);

    /// <summary>The sanitized HTML the source would render to; nothing is stored.</summary>
    Task<string> PreviewAsync(CmsPreviewRequest request, CancellationToken cancellationToken = default);
}
