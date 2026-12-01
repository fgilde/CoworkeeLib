using System.ComponentModel;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Cms;
using Coworkee.Core.Results;

namespace Coworkee.Cms.Features.Pages;

[RequiresPermission(CmsPermissions.Manage)]
[Description("Creates a page (Markdown or HTML source, address, access, layout, footer placement); stores it as version 1.")]
public sealed record CreateCmsPageCommand(SaveCmsPageRequest Page) : ICommand<Result<CmsPageDto>>;
