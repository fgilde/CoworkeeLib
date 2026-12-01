using System.ComponentModel;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Cms;
using Coworkee.Core.Results;

namespace Coworkee.Cms.Features.Pages;

/// <param name="ExpectedVersion">The newest version the caller knows; another save in between answers 409 Conflict. Null skips the check.</param>
[RequiresPermission(CmsPermissions.Manage)]
[Description("Restores title, format and source of an earlier version of a page as a new version.")]
public sealed record RestoreCmsPageVersionCommand(Guid Id, int Number, int? ExpectedVersion = null) : ICommand<Result<CmsPageDto>>;
