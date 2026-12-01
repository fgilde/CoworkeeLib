using System.Text.RegularExpressions;
using Coworkee.Client.Blazor.Api;
using Coworkee.Contracts.Cms;

namespace Coworkee.Client.Blazor.Cms.Api;

internal sealed partial class CmsApi(HttpClient http) : ApiClientBase(http), ICmsApi
{
    private const string Root = "api/v1/cms/pages";

    public async Task<CmsPageViewDto?> GetPageAsync(string slug, CancellationToken cancellationToken = default)
    {
        // the slug comes from the address bar: one that no page can have ("..", "?") never reaches the API
        if (slug.Length > SaveCmsPageRequest.SlugLength || !Slug().IsMatch(slug))
        {
            return null;
        }

        try
        {
            return await GetAsync<CmsPageViewDto>($"{Root}/by-slug/{slug}", cancellationToken);
        }
        catch (ApiException e) when (e.Status == 404)
        {
            return null;
        }
    }

    public async Task<IReadOnlyList<CmsVisiblePageDto>> GetVisiblePagesAsync(CancellationToken cancellationToken = default) =>
        await GetAsync<CmsVisiblePageDto[]>($"{Root}/visible", cancellationToken);

    [GeneratedRegex(SaveCmsPageRequest.SlugPattern)]
    private static partial Regex Slug();
}
