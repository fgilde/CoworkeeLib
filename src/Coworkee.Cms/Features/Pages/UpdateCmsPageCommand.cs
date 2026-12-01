using System.ComponentModel;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Cms;
using Coworkee.Core.Results;

namespace Coworkee.Cms.Features.Pages;

[RequiresPermission(CmsPermissions.Manage)]
[Description("Replaces source, address, access, layout and footer placement of a page (send every field; access is required, read the page first); every save adds a version.")]
public sealed record UpdateCmsPageCommand(Guid Id, SaveCmsPageRequest Page) : ICommand<Result<CmsPageDto>>;
