using System.ComponentModel;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Cms;
using Coworkee.Core.Results;

namespace Coworkee.Cms.Features.Pages;

[RequiresPermission(CmsPermissions.Manage)]
[Description("Restores title, format and source of an earlier version of a page as a new version.")]
public sealed record RestoreCmsPageVersionCommand(Guid Id, int Number) : ICommand<Result<CmsPageDto>>;
