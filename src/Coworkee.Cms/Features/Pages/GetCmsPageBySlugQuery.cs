using System.ComponentModel;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Cms;
using Coworkee.Core.Results;

namespace Coworkee.Cms.Features.Pages;

// no [RequiresPermission]: the handler applies the page's access rule, also for signed-out callers
[Description("Opens a page by its address if the caller may see it; unknown and hidden pages are both not found.")]
public sealed record GetCmsPageBySlugQuery(string Slug) : IQuery<Result<CmsPageViewDto>>;

[Description("Lists the pages the caller may open.")]
public sealed record GetVisibleCmsPagesQuery : IQuery<Result<IReadOnlyList<CmsVisiblePageDto>>>;
