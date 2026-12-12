using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Results;

namespace Coworkee.Identity.Users;

[RequiresPermission(IdentityPermissions.Users.Manage)]
[Coworkee.Contracts.EntityPage("/admin/users/{Id}")]
public sealed record UpdateUser(Guid Id, UpdateUserRequest User) : ICommand<Result>;
