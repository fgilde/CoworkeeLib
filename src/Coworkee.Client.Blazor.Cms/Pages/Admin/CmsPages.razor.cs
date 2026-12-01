using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Cms.Api;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Contracts.Cms;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.Cms.Pages.Admin;

/// <summary>The pages of the tenant (OData set CmsPages), live: a new page, a save or a delete in any session shows at once.</summary>
public partial class CmsPages
{
    private static readonly string[] SearchFields = [nameof(CmsPageSummaryDto.Title), nameof(CmsPageSummaryDto.Slug)];

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private ICmsApi Api { get; set; } = null!;

    [Inject] private CmsOptions Options { get; set; } = null!;

    [Inject] private CoworkeePages Links { get; set; } = null!;

    [Inject] private NavigationManager Nav { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    private string? Edit(CmsPageSummaryDto page) => Links.Href($"/admin/pages/{page.Id}");

    private void Create() => Nav.NavigateTo(Links.Href("/admin/pages/new") ?? string.Empty);

    private async Task DeleteAsync(IReadOnlyCollection<CmsPageSummaryDto> pages)
    {
        foreach (var page in pages)
        {
            await Snackbar.RunAsync(() => Api.DeletePageAsync(page.Id), L["{0} deleted", page.Title]);
        }
    }
}
