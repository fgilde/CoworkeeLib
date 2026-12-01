using System.ComponentModel;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Cms;
using Coworkee.Core.Results;

namespace Coworkee.Cms.Features.Pages;

[RequiresPermission(CmsPermissions.Manage)]
[Description("Renders Markdown or HTML source to the sanitized HTML a page would show, without storing anything.")]
public sealed record PreviewCmsPageQuery(CmsFormat Format, string Content) : IQuery<Result<string>>;
