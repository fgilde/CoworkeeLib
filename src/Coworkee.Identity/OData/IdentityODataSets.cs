using Coworkee.Contracts.Identity;
using Coworkee.Core.Results;
using Coworkee.Identity.Domain;
using Coworkee.Identity.Groups;
using Coworkee.Identity.Users;
using Coworkee.OData;
using Coworkee.OData.GlobalSearch;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Identity.OData;

/// <summary>Users, roles and groups as OData sets for the admin tables; exposed where the host loads <see cref="CoworkeeODataModule"/>.</summary>
internal static class IdentityODataSets
{
    public static void AddIdentityODataSets(this IServiceCollection services)
    {
        services.AddODataEntity<User>("Users", IdentityPermissions.Users.View,
            u => u.PasswordHash, u => u.PasswordHistory, u => u.KeptSession, u => u.SecurityStamp, u => u.ConcurrencyStamp, u => u.NormalizedEmail, u => u.NormalizedUserName);
        // update finds users by the key column the wizard picks (e-mail address or user name, whatever the case); undo erases the users the import created
        services.AddODataImport<UserImportRow, Result<Guid>>("Users", (id, row) => new ImportUser(id, row), id => new Users.Privacy.DeleteUser(id), UserImportHintAsync);
        services.AddODataEntity<Role>("Roles", IdentityPermissions.Roles.View, r => r.NormalizedName, r => r.ConcurrencyStamp);
        // members can be thousands per group: the set leaves them out (the Users set filters by Groups/any(...)); roles are few and auto-included
        services.AddODataEntity<UserGroup>("Groups", IdentityPermissions.Groups.View, g => g.Members);
        services.AddODataImport<GroupImportRow, Result<Guid>>("Groups", row => new ImportGroup(row));
        services.AddSingleton<Coworkee.OData.Computed.IODataComputedPropertySource, GroupODataProperties>();
        services.AddODataEntity<ApiKeys.ApiKey>("ApiKeys", ApiKeyPermissions.Manage, o => o.Hide(k => k.SecretHash, k => k.PublishableSecret).DisplayName("API keys"));
        services.AddODataEntity<Sessions.UserSession>("UserSessions", IdentityPermissions.Sessions.View, o => o.DisplayName("Sessions"));
        services.AddScoped<IODataEntityFilter<User>, UserODataFilter>();
        services.AddScoped<IODataEntityFilter<Role>, RoleODataFilter>();
        services.AddScoped<IODataEntityFilter<UserGroup>, GroupODataFilter>();
        services.AddScoped<IODataEntityFilter<ApiKeys.ApiKey>, ApiKeyODataFilter>();
        services.AddScoped<IODataEntityFilter<Sessions.UserSession>, UserSessionODataFilter>();
        services.AddGlobalSearch<User>(s => s.Fields(u => u.UserName, u => u.Email, u => u.FirstName, u => u.LastName)
            .Title(u => $"{u.FirstName} {u.LastName}".Trim() is { Length: > 0 } name ? name : u.UserName).Subtitle(u => u.Email)
            .Url(u => $"/admin/users/{u.Id}").Thumbnail(u => u.AvatarUrl).Icon("Person"));
        services.AddGlobalSearch<Role>(s => s.Fields(r => r.Name, r => r.Description).Subtitle(r => r.Description).Url(r => $"/admin/roles/{r.Id}").Icon("Shield"));
        services.AddGlobalSearch<UserGroup>(s => s.Fields(g => g.Name, g => g.Description).Subtitle(g => g.Description).Url(g => $"/admin/groups?group={g.Id}").Icon("Groups"));
    }

    private static async Task<string?> UserImportHintAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        services.GetService<IUserInvitations>() is { } invitations && await invitations.CanSendAsync(cancellationToken)
            ? "Passwords are not imported. New active users get an invitation mail to choose their password."
            : "Passwords are not imported, and no mail server is set up: new users get no invitation. Set their passwords on their user pages, or send them a password reset from the user list once mail works.";
}
