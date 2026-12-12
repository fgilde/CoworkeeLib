using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Results;

namespace Coworkee.Identity.Roles;

[RequiresPermission(IdentityPermissions.Roles.Manage)]
[Coworkee.Contracts.EntityPage("/admin/roles/{Result}")]
public sealed record CreateRole(RoleRequest Role) : ICommand<Result<Guid>>;
