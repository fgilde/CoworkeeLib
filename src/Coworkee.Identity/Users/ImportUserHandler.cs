using Coworkee.Application.Messaging;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Results;
using Coworkee.Core.Security;
using Coworkee.Identity.Domain;
using Coworkee.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Identity.Users;

/// <summary>
/// The checks of the users page: a new user goes through <see cref="CreateUserHandler.CreateAsync"/> (roles and groups the importer may hand out, his
/// reach), a found one through <see cref="UpdateUserHandler"/> (the account guard, the last administrator) after its new roles and groups passed the same
/// checks, so a refused row writes nothing.
/// </summary>
internal sealed class ImportUserHandler(
    CoworkeeDbContext db, ICurrentUser currentUser, UserManager<User> users, CreateUserHandler creator, IHandler<UpdateUser, Result> updater, AccountGuard guard,
    IServiceProvider services, Fields.UserFieldValidation fields)
    : IHandler<ImportUser, Result<Guid>>
{
    private static readonly char[] Separators = [',', ';'];

    private static readonly Error EmailChange = Error.Validation(nameof(UserImportRow.Email), "An import cannot change the e-mail address of an existing user.");

    public async Task<Result<Guid>> HandleAsync(ImportUser command, CancellationToken cancellationToken)
    {
        var roles = await RolesAsync(command.Row.Roles, cancellationToken);
        if (!roles.IsSuccess)
        {
            return roles.Error!;
        }

        var groups = await GroupsAsync(command.Row.Groups, cancellationToken);
        if (!groups.IsSuccess)
        {
            return groups.Error!;
        }

        return command.Id is { } id
            ? await UpdateAsync(id, command.Row, roles.Value, groups.Value, cancellationToken)
            : await CreateAsync(command.Row, roles.Value, groups.Value, cancellationToken);
    }

    private async Task<Result<Guid>> CreateAsync(UserImportRow row, List<Guid> roles, List<Guid> groups, CancellationToken cancellationToken)
    {
        var email = row.Email.Trim();
        var user = new User
        {
            TenantId = currentUser.TenantId!.Value,
            UserName = Clean(row.UserName) ?? email,
            Email = email,
            EmailConfirmed = true,
            FirstName = Clean(row.FirstName),
            LastName = Clean(row.LastName),
            PhoneNumber = Clean(row.PhoneNumber),
            Street = Clean(row.Street),
            ZipCode = Clean(row.ZipCode),
            City = Clean(row.City),
            Country = Clean(row.Country),
            IsActive = row.IsActive,
            Properties = await fields.ApplyAsync(null, row.Properties, UserFieldEditor.Import, cancellationToken),
        };
        if ((await creator.CreateAsync(user, null, roles, groups, cancellationToken)).Error is { } error)
        {
            return error;
        }

        // no password: the user chooses one from the invitation; without a mail server the administrator sets it (the wizard says so)
        if (user.IsActive && services.GetService<IUserInvitations>() is { } invitations && await invitations.CanSendAsync(cancellationToken))
        {
            await invitations.SendAsync(user, cancellationToken);
        }

        return user.Id;
    }

    private async Task<Result<Guid>> UpdateAsync(Guid id, UserImportRow row, List<Guid> roles, List<Guid> groups, CancellationToken cancellationToken)
    {
        if (await db.Set<User>().SingleOrDefaultAsync(u => u.Id == id && u.TenantId == currentUser.TenantId, cancellationToken) is not { } user)
        {
            return UserErrors.NotFound;
        }

        if (!string.Equals(user.Email, row.Email.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return EmailChange;
        }

        if (await guard.CheckUserAsync(id, cancellationToken) is { } refused)
        {
            return refused;
        }

        var newRoles = roles.Except(await db.Set<IdentityUserRole<Guid>>().Where(r => r.UserId == id).Select(r => r.RoleId).ToListAsync(cancellationToken)).ToList();
        if (await creator.RolesErrorAsync(newRoles, cancellationToken) is { } restricted)
        {
            return restricted;
        }

        var newGroups = groups.Except(await db.Set<UserGroupMember>().Where(m => m.UserId == id).Select(m => m.GroupId).ToListAsync(cancellationToken)).ToList();
        if (newGroups.Count > 0 && await creator.GroupsErrorAsync(newGroups, cancellationToken) is { } groupError)
        {
            return groupError;
        }

        // before the update, which saves: an import restores recorded consents, which the admin's editor refuses
        user.Properties = await fields.ApplyAsync(user.Properties, row.Properties, UserFieldEditor.Import, cancellationToken);
        var request = new UpdateUserRequest(
            Clean(row.FirstName), Clean(row.LastName), row.IsActive, UserName: Clean(row.UserName), PhoneNumber: row.PhoneNumber ?? string.Empty,
            Address: new PostalAddress(row.Street, row.ZipCode, row.City, row.Country));
        if ((await updater.HandleAsync(new UpdateUser(id, request), cancellationToken)).Error is { } updateError)
        {
            return updateError;
        }

        db.AddRange(newRoles.Select(roleId => new IdentityUserRole<Guid> { UserId = id, RoleId = roleId }));
        db.AddRange(newGroups.Select(groupId => new UserGroupMember { GroupId = groupId, UserId = id }));
        return id;
    }

    // roles of the tenant and global ones, by name whatever the case (as Identity compares them)
    private async Task<Result<List<Guid>>> RolesAsync(string? text, CancellationToken cancellationToken)
    {
        var ids = new List<Guid>();
        foreach (var name in Split(text))
        {
            var normalized = users.NormalizeName(name);
            var found = await db.Set<Role>().Where(r => r.NormalizedName == normalized && (r.TenantId == null || r.TenantId == currentUser.TenantId))
                .OrderBy(r => r.TenantId == null).Select(r => (Guid?)r.Id).FirstOrDefaultAsync(cancellationToken);
            if (found is not { } id)
            {
                return Error.Validation(nameof(UserImportRow.Roles), $"No role is named \"{name}\".");
            }

            ids.Add(id);
        }

        return ids.Distinct().ToList();
    }

    // a path from the root ("Customer A/Hamburg") or a name only one group of the tenant has; the reach is checked with the other assignment rules
    private async Task<Result<List<Guid>>> GroupsAsync(string? text, CancellationToken cancellationToken)
    {
        var groups = db.Set<UserGroup>();
        var ids = new List<Guid>();
        foreach (var entry in Split(text))
        {
            Guid? id = null;
            if (entry.Contains('/'))
            {
                foreach (var segment in entry.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    var parent = id;
                    id = await groups.Where(g => g.ParentId == parent && g.Name == segment).Select(g => (Guid?)g.Id).SingleOrDefaultAsync(cancellationToken);
                    if (id is null)
                    {
                        break;
                    }
                }
            }
            else
            {
                var named = await groups.Where(g => g.Name == entry).Select(g => g.Id).Take(2).ToListAsync(cancellationToken);
                if (named.Count > 1)
                {
                    return Error.Validation(nameof(UserImportRow.Groups), $"More than one group is named \"{entry}\": write its path, e.g. \"Parent/{entry}\".");
                }

                id = named.Count == 1 ? named[0] : null;
            }

            if (id is null)
            {
                return Error.Validation(nameof(UserImportRow.Groups), $"No group \"{entry}\".");
            }

            ids.Add(id.Value);
        }

        return ids.Distinct().ToList();
    }

    private static string[] Split(string? text) => (text ?? string.Empty).Split(Separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
