using System.ComponentModel;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Cms;
using Coworkee.Core.Results;

namespace Coworkee.Cms.Features.Pages;

[RequiresPermission(CmsPermissions.Manage)]
[Description("Reads one version of a page with its source and rendered HTML.")]
public sealed record GetCmsPageVersionQuery(Guid Id, int Number) : IQuery<Result<CmsPageVersionDto>>;
