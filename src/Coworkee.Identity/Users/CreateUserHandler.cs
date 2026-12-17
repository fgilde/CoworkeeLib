using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Results;
using Coworkee.Core.Security;
using Coworkee.Identity.Domain;
using Coworkee.Identity.Setup;
using Coworkee.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.Identity.Users;

internal sealed class CreateUserHandler(
    UserManager<User> users, CoworkeeDbContext db, ICurrentUser currentUser, AccountGuard guard, AdminReach reach, IPermissionChecker permissions,
    Fields.UserFieldValidation fields)
    : IHandler<CreateUser, Result<UserDto>>
{
    private static readonly Error UnknownGroup = Error.Validation(nameof(CreateUserRequest.GroupIds), "Unknown group.");

    // the same answer the pipeline gives for a missing [RequiresPermission]
    private static readonly Error NoMembers = Error.Forbidden("auth.forbidden", $"Permission '{IdentityPermissions.Groups.ManageMembers}' is required.");

    // a group-scoped administrator places the user in his groups, else he could not reach him afterwards
    private static readonly Error GroupRequired = Error.Validation(nameof(CreateUserRequest.GroupIds), "Choose at least one group you administer.");

    public async Task<Result<UserDto>> HandleAsync(CreateUser command, CancellationToken cancellationToken)
    {
        var request = command.User;
        var email = request.Email.Trim();
        var user = new User
        {
            TenantId = currentUser.TenantId!.Value,
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FirstName = request.FirstName,
            LastName = request.LastName,
            MustChangePassword = request.MustChangePassword,
            IsActive = request.IsActive,
            Properties = await fields.ApplyAsync(null, request.Properties, UserFieldEditor.Admin, cancellationToken),
        };

        if ((await CreateAsync(user, request.Password, request.RoleIds, request.GroupIds, cancellationToken)).Error is { } error)
        {
            return error;
        }

        var roleIds = request.RoleIds ?? [];
        var roles = await db.Set<Role>().Where(r => roleIds.Contains(r.Id)).Select(r => new RoleRefDto(r.Id, r.Name!)).ToListAsync(cancellationToken);
        return user.ToDto(new Dictionary<Guid, List<RoleRefDto>> { [user.Id] = roles });
    }

    /// <summary>
    /// Stores <paramref name="user"/> (of the caller's tenant) with its roles and groups after the checks of a user manager: known roles and groups he
    /// may hand out, groups of his reach. Nothing is written when a check fails.
    /// </summary>
    internal async Task<Result> CreateAsync(User user, string? password, IReadOnlyList<Guid>? roles, IReadOnlyList<Guid>? groups, CancellationToken cancellationToken)
    {
        var roleIds = roles?.Distinct().ToList() ?? [];
        if (await RolesErrorAsync(roleIds, cancellationToken) is { } error)
        {
            return error;
        }

        var groupIds = groups?.Distinct().ToList() ?? [];
        if (await GroupsErrorAsync(groupIds, cancellationToken) is { } groupError)
        {
            return groupError;
        }

        var created = password is null ? await users.CreateAsync(user) : await users.CreateAsync(user, password);
        if (!created.Succeeded)
        {
            return IdentityErrors.ToError(created);
        }

        db.AddRange(roleIds.Select(id => new IdentityUserRole<Guid> { UserId = user.Id, RoleId = id }));
        db.AddRange(groupIds.Select(id => new UserGroupMember { GroupId = id, UserId = user.Id }));
        return Result.Success();
    }

    internal async Task<Error?> RolesErrorAsync(List<Guid> roleIds, CancellationToken cancellationToken)
    {
        if (await db.Set<Role>().CountAsync(r => roleIds.Contains(r.Id) && (r.TenantId == null || r.TenantId == currentUser.TenantId), cancellationToken) != roleIds.Count)
        {
            return Error.Validation(nameof(CreateUserRequest.RoleIds), "Unknown role.");
        }

        return await guard.CheckRolesAsync(roleIds, cancellationToken);
    }

    internal async Task<Error?> GroupsErrorAsync(List<Guid> groupIds, CancellationToken cancellationToken)
    {
        if (groupIds.Count == 0)
        {
            return await reach.AllAsync(cancellationToken) ? null : GroupRequired;
        }

        if (!await permissions.IsGrantedAsync(IdentityPermissions.Groups.ManageMembers, cancellationToken))
        {
            return NoMembers;
        }

        // the tenant filter hides groups of other tenants
        var known = await (await reach.FilterGroupsAsync(db.Set<UserGroup>(), cancellationToken)).CountAsync(g => groupIds.Contains(g.Id), cancellationToken);
        return known != groupIds.Count ? UnknownGroup : await guard.CheckGroupsAsync(groupIds, cancellationToken);
    }
}
