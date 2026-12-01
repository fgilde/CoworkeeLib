using System.Text.RegularExpressions;
using Coworkee.Client.Blazor.Api;
using Coworkee.Contracts.Cms;

namespace Coworkee.Client.Blazor.Cms.Api;

internal sealed partial class CmsApi(HttpClient http) : ApiClientBase(http), ICmsApi
{
    private const string Root = "api/v1/cms/pages";

    public async Task<CmsPageViewDto?> GetPageAsync(string slug, CancellationToken cancellationToken = default)
    {
        // slugs are lower case: /pages/Imprint opens "imprint"
        slug = slug.ToLowerInvariant();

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

    public Task<CmsPageDto> GetPageAsync(Guid id, CancellationToken cancellationToken = default) => GetAsync<CmsPageDto>($"{Root}/{id}", cancellationToken);

    public Task<CmsPageDto> CreatePageAsync(SaveCmsPageRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<CmsPageDto>(HttpMethod.Post, Root, request, cancellationToken);

    public Task<CmsPageDto> UpdatePageAsync(Guid id, SaveCmsPageRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<CmsPageDto>(HttpMethod.Put, $"{Root}/{id}", request, cancellationToken);

    public Task DeletePageAsync(Guid id, CancellationToken cancellationToken = default) => SendAsync(HttpMethod.Delete, $"{Root}/{id}", null, cancellationToken);

    public async Task<IReadOnlyList<CmsPageVersionDto>> GetVersionsAsync(Guid id, CancellationToken cancellationToken = default) =>
        await GetAsync<CmsPageVersionDto[]>($"{Root}/{id}/versions", cancellationToken);

    public Task<CmsPageVersionDto> GetVersionAsync(Guid id, int number, CancellationToken cancellationToken = default) =>
        GetAsync<CmsPageVersionDto>($"{Root}/{id}/versions/{number}", cancellationToken);

    public Task<CmsPageDto> RestoreVersionAsync(Guid id, int number, int? expectedVersion = null, CancellationToken cancellationToken = default) =>
        SendAsync<CmsPageDto>(HttpMethod.Post, $"{Root}/{id}/versions/{number}/restore{(expectedVersion is { } expected ? $"?expectedVersion={expected}" : null)}", null, cancellationToken);

    public Task<string> PreviewAsync(CmsPreviewRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<string>(HttpMethod.Post, $"{Root}/preview", request, cancellationToken);

    [GeneratedRegex(SaveCmsPageRequest.SlugPattern)]
    private static partial Regex Slug();
}
