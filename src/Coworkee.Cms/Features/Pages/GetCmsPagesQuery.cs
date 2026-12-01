using System.ComponentModel;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Cms;
using Coworkee.Core.Results;

namespace Coworkee.Cms.Features.Pages;

[RequiresPermission(CmsPermissions.Manage)]
[Description("Lists all pages of the tenant with address, title, access and footer placement, ordered by address.")]
public sealed record GetCmsPagesQuery : IQuery<Result<IReadOnlyList<CmsPageSummaryDto>>>;
