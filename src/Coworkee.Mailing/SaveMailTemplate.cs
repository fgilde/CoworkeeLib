using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Mailing;
using Coworkee.Core.Results;

namespace Coworkee.Mailing;

[RequiresPermission(MailPermissions.Templates.Manage)]
[Coworkee.Contracts.EntityPage("/admin/mail/templates/{Name}/{Culture}")]
public sealed record SaveMailTemplate(string Name, string Culture, SaveMailTemplateRequest Content) : ICommand<Result>;
