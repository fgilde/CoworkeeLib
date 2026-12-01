using Coworkee.Contracts.Cms;

namespace Coworkee.Client.Blazor.Cms.Api;

public interface ICmsApi
{
    /// <summary>The page at <paramref name="slug"/> as the caller may see it; null when it is missing or not visible to him.</summary>
    Task<CmsPageViewDto?> GetPageAsync(string slug, CancellationToken cancellationToken = default);

    /// <summary>The pages the caller may open (also signed out: the anonymous ones), for navigation, header and footer.</summary>
    Task<IReadOnlyList<CmsVisiblePageDto>> GetVisiblePagesAsync(CancellationToken cancellationToken = default);
}
