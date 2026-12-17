using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Data;
using Coworkee.Client.Blazor.Data.Admin;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts.Data;
using Coworkee.Contracts.Identity;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.Components.Roles;

/// <summary>
/// The users who have a role, as a users table: those given it directly and the members of groups that have it. Users.Manage adds users from the user
/// selection and takes it from those who have it directly (the same requests as the roles tab of a user); a role through a group changes on the group.
/// The page shows the tab with Users.View; the groups that have the role need Groups.View, without it the table lists the direct users only.
/// </summary>
public partial class RoleUsersTab
{
    private static readonly string[] SearchFields = [nameof(RoleUserRow.Email), nameof(RoleUserRow.FirstName), nameof(RoleUserRow.LastName)];
    private CoworkeeDataTable<RoleUserRow>? _table;
    private Dictionary<Guid, string>? _groups;
    private bool _canManage;
    private bool _canViewGroups;
    private ITableDataSource<RoleUserRow>? _source;

    [Inject] private ICoworkeeApi Api { get; set; } = null!;

    [Inject] private IODataClient OData { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private CoworkeePages Links { get; set; } = null!;

    [Inject] private PermissionStore Permissions { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Parameter, EditorRequired] public RoleDto Role { get; set; } = null!;

    // the server resolves the memberships: the URL grows with the groups that have the role (few), not with its users
    private string Filter => _groups is { Count: > 0 } groups
        ? $"Roles/any(r: r/RoleId eq {Role.Id}) or Groups/any(m: m/GroupId in ({string.Join(",", groups.Keys)}))"
        : $"Roles/any(r: r/RoleId eq {Role.Id})";

    protected override async Task OnInitializedAsync()
    {
        _source = new UsersWithRoles(OData);
        _canManage = await Permissions.HasAsync(IdentityPermissions.Users.Manage);
        _canViewGroups = await Permissions.HasAsync(IdentityPermissions.Groups.View);
        await LoadGroupsAsync();
    }

    private async Task LoadGroupsAsync()
    {
        var groups = new Dictionary<Guid, string>();
        if (_canViewGroups)
        {
            var query = new ODataQuery { Filter = $"Roles/any(r: r/RoleId eq {Role.Id})", Select = $"{nameof(GroupRow.Id)},{nameof(GroupRow.Name)}", Count = false };
            await Snackbar.RunAsync(async () => groups = (await OData.QueryAsync<GroupRow>("Groups", query)).Items.ToDictionary(g => g.Id, g => g.Name));
        }

        _groups = groups;
    }

    // a group got or lost the role: the filter changes and the table reloads with it; member and direct changes reload the table on its own topic
    private Task GroupsChangedAsync() => InvokeAsync(async () =>
    {
        await LoadGroupsAsync();
        StateHasChanged();
    });

    private IEnumerable<(Guid Id, string Name)> GroupsOf(RoleUserRow user) =>
        (user.Groups ?? []).Select(m => m.GroupId).Where(_groups!.ContainsKey).Select(id => (id, _groups![id])).OrderBy(g => g.Item2, StringComparer.CurrentCultureIgnoreCase);

    private async Task AddAsync()
    {
        // who has the role directly is not offered again; a member of a group with the role may get it directly as well
        if (await Users.AddUsersDialog.PickAsync(Dialogs, L["Add users to {0}", Role.Name], $"not Roles/any(r: r/RoleId eq {Role.Id})") is not { Count: > 0 } ids)
        {
            return;
        }

        // one request per user, as on the roles tab of a user: the account rules check each, a refused one does not stop the others
        var added = 0;
        foreach (var id in ids)
        {
            added += await Snackbar.RunAsync(() => Api.AddUserRoleAsync(id, Role.Id)) ? 1 : 0;
        }

        if (added > 0)
        {
            Snackbar.Add(L["Users added: {0}", added], Severity.Success);
        }

        await ReloadAsync();
    }

    private async Task RemoveAsync(RoleUserRow user)
    {
        if (await Snackbar.RunAsync(() => Api.RemoveUserRoleAsync(user.Id, Role.Id)))
        {
            await ReloadAsync();
        }
    }

    // the own change reloads at once; those of others arrive on the topic of the table
    private Task ReloadAsync() => _table?.ReloadAsync() ?? Task.CompletedTask;

    /// <summary>The set "Users" with the roles and memberships of each user: the set returns these collections only when they are selected.</summary>
    private sealed class UsersWithRoles(IODataClient odata) : ITableDataSource<RoleUserRow>
    {
        public const string Select = "Id,Email,FirstName,LastName,IsActive,Roles,Groups";

        public Task<ODataPage<RoleUserRow>> QueryAsync(ODataQuery query, CancellationToken cancellationToken = default) =>
            odata.QueryAsync<RoleUserRow>("Users", query with { Select = query.Select ?? Select }, cancellationToken);
    }
}
