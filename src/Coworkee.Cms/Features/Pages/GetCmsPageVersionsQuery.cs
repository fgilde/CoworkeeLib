using System.ComponentModel;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Cms;
using Coworkee.Core.Results;

namespace Coworkee.Cms.Features.Pages;

[RequiresPermission(CmsPermissions.Manage)]
[Description("Lists the versions of a page, newest first, without their source.")]
public sealed record GetCmsPageVersionsQuery(Guid Id) : IQuery<Result<IReadOnlyList<CmsPageVersionDto>>>;
