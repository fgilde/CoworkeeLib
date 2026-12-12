using Coworkee.Client.Blazor.Api;
using Coworkee.Contracts.Identity;
using Microsoft.AspNetCore.Components;

namespace Coworkee.Client.Blazor.Pages.Admin;

public partial class RoleDetail : IDisposable
{
    [Inject] private Navigation.CoworkeePages Links { get; set; } = null!;

    [Inject] private ICoworkeeApi Api { get; set; } = null!;

    [Inject] private Localization.CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private MudBlazor.ISnackbar Snackbar { get; set; } = null!;

    [Inject] private MudBlazor.IDialogService Dialogs { get; set; } = null!;

    [Inject] private Security.PermissionStore Permissions { get; set; } = null!;

    [Inject] private Ai.AssistantSurface Surface { get; set; } = null!;

    private IDisposable? _record;

    private RoleDto? _role;
    private bool _canManageDataFilters;

    private int _tab;

    /// <summary><c>data-filters</c> opens the Data filters tab.</summary>
    [SupplyParameterFromQuery(Name = "tab")] public string? Tab { get; set; }

    [Parameter] public Guid Id { get; set; }

    // read_page knows "this one"
    protected override void OnInitialized() => _record = Surface.ShowRecord("Roles", () => Id.ToString());

    public void Dispose() => _record?.Dispose();

    protected override async Task OnInitializedAsync()
    {
        _canManageDataFilters = await Permissions.HasAsync(Contracts.DataFilters.DataFilterPermissions.ManageRoles);
        _tab = Tab == "data-filters" && _canManageDataFilters ? 1 : 0;
    }

    protected override async Task OnParametersSetAsync() => _role = (await Api.GetRolesAsync()).FirstOrDefault(r => r.Id == Id);

    private async Task EditAsync()
    {
        if (_role is { } role && await RoleForm.EditAsync(Dialogs, Api, L["Edit role"], role))
        {
            Snackbar.Add(L["Role saved"], MudBlazor.Severity.Success);
            await OnParametersSetAsync();
        }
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
