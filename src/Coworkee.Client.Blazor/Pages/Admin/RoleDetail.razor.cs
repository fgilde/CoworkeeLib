using Coworkee.Client.Blazor.Api;
using Coworkee.Contracts.Identity;
using Microsoft.AspNetCore.Components;

namespace Coworkee.Client.Blazor.Pages.Admin;

/// <summary>
/// A role: name and description edited in place (each saved when the field is left), the registration flags, its permissions, its users and its data filters.
/// System roles stay as they are; a role code finds by its name (<see cref="RoleDto.FixedBy"/>) keeps the name, its description can change.
/// </summary>
public partial class RoleDetail : IDisposable
{
    [Inject] private Navigation.CoworkeePages Links { get; set; } = null!;

    [Inject] private ICoworkeeApi Api { get; set; } = null!;

    [Inject] private Localization.CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private MudBlazor.ISnackbar Snackbar { get; set; } = null!;

    [Inject] private Security.PermissionStore Permissions { get; set; } = null!;

    [Inject] private Ai.AssistantSurface Surface { get; set; } = null!;

    private IDisposable? _record;

    private RoleDto? _role;
    private string? _name;
    private string? _description;
    private bool _canManage;
    private bool _canViewUsers;
    private bool _canManageDataFilters;

    private int _tab;

    /// <summary><c>users</c> opens the Users tab, <c>data-filters</c> the Data filters tab.</summary>
    [SupplyParameterFromQuery(Name = "tab")] public string? Tab { get; set; }

    [Parameter] public Guid Id { get; set; }

    // read_page knows "this one"
    protected override void OnInitialized() => _record = Surface.ShowRecord("Roles", () => Id.ToString());

    public void Dispose() => _record?.Dispose();

    protected override async Task OnInitializedAsync()
    {
        _canManage = await Permissions.HasAsync(IdentityPermissions.Roles.Manage);
        _canViewUsers = await Permissions.HasAsync(IdentityPermissions.Users.View);
        _canManageDataFilters = await Permissions.HasAsync(Contracts.DataFilters.DataFilterPermissions.ManageRoles);
        _tab = Tab switch
        {
            "users" when _canViewUsers => 1,
            "data-filters" when _canManageDataFilters => _canViewUsers ? 2 : 1,
            _ => 0,
        };
    }

    // also after a change in another session (EntityWatch): the fields show what is saved
    protected override async Task OnParametersSetAsync()
    {
        _role = (await Api.GetRolesAsync()).FirstOrDefault(r => r.Id == Id);
        (_name, _description) = (_role?.Name, _role?.Description);
    }

    private async Task RenameAsync(string? name)
    {
        _name = name;
        if (_role is not { } role || string.IsNullOrWhiteSpace(name) || name.Trim() == role.Name)
        {
            return;
        }

        // the server checks length and that no other role has the name; refused, the field goes back to the saved name
        await SaveAsync(role with { Name = name.Trim() });
    }

    private async Task DescribeAsync(string? description)
    {
        _description = description;
        if (_role is { } role && (string.IsNullOrWhiteSpace(description) ? null : description) != role.Description)
        {
            await SaveAsync(role with { Description = string.IsNullOrWhiteSpace(description) ? null : description });
        }
    }

    // the flags stay null in the request, so they keep their values
    private async Task SaveAsync(RoleDto changed)
    {
        if (await Snackbar.RunAsync(() => Api.UpdateRoleAsync(changed.Id, new RoleRequest(changed.Name, changed.Description)), L["Role saved"]))
        {
            _role = changed;
        }

        (_name, _description) = (_role!.Name, _role.Description);
    }

    private async Task SetSelectableAsync(bool selectable)
    {
        if (_role is { } role && await Snackbar.RunAsync(() => Api.UpdateRoleAsync(role.Id, new RoleRequest(role.Name, role.Description, selectable))))
        {
            _role = role with { SelectableForRegistration = selectable };
        }
    }

    private async Task SetDefaultAsync(bool isDefault)
    {
        if (_role is { } role && await Snackbar.RunAsync(() => Api.UpdateRoleAsync(role.Id, new RoleRequest(role.Name, role.Description, IsDefault: isDefault))))
        {
            _role = role with { IsDefault = isDefault };
        }
    }
}
