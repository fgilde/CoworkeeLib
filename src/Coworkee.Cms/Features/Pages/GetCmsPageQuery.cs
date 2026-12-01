using System.ComponentModel;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Cms;
using Coworkee.Core.Results;

namespace Coworkee.Cms.Features.Pages;

[RequiresPermission(CmsPermissions.Manage)]
[Description("Reads a page with its source, rendered HTML, access and placement.")]
public sealed record GetCmsPageQuery(Guid Id) : IQuery<Result<CmsPageDto>>;
