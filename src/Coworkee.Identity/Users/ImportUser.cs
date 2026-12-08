using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Results;

namespace Coworkee.Identity.Users;

/// <summary>
/// Creates a user without password (<paramref name="Id"/> null) or changes the one the import's key column found; listed roles and groups are added,
/// none is taken away. A new active user gets the invitation mail when a mail server is configured.
/// </summary>
[RequiresPermission(IdentityPermissions.Users.Manage)]
[AiTool(Exclude = true)]
public sealed record ImportUser(Guid? Id, UserImportRow Row) : ICommand<Result<Guid>>;
