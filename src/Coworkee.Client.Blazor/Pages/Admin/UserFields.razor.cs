using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts.Identity;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using MudBlazor;

namespace Coworkee.Client.Blazor.Pages.Admin;

/// <summary>
/// The user fields of the app (system tenant): built-ins, the code's and those added here; their order, what registration asks, what users and
/// administrators see. A field from code changes only in what <see cref="UserFieldDialog.Overridable"/> names; deleting archives, its values stay until
/// "Delete stored values".
/// </summary>
public partial class UserFields
{
    private IReadOnlyList<UserFieldAdminDto>? _fields;
    private bool _system;
    private bool _showDeleted;
    private bool _reordering;

    [Inject] private IUserFieldApi Api { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [CascadingParameter] private Task<AuthenticationState>? AuthenticationState { get; set; }

    private List<UserFieldAdminDto> Active => [.. (_fields ?? []).Where(f => !f.Archived)];

    private List<UserFieldAdminDto> Archived => [.. (_fields ?? []).Where(f => f.Archived)];

    protected override async Task OnInitializedAsync()
    {
        _system = AuthenticationState is null || !SystemTenant.IsOutside((await AuthenticationState).User);
        if (_system)
        {
            await LoadAsync();
        }
    }

    // also when another administrator changed a field (realtime)
    private async Task LoadAsync()
    {
        if (!_system)
        {
            return;
        }

        await Snackbar.RunAsync(async () => _fields = [.. (await Api.GetAdminAsync()).OrderBy(f => f.Field.Order)]);
    }

    private static string SourceText(UserFieldSource source) => source switch
    {
        UserFieldSource.BuiltIn => "Built-in",
        UserFieldSource.Code => "From code",
        _ => "Added here",
    };

    private string RegistrationText(UserFieldDefinition field) => field.Registration switch
    {
        UserFieldRegistration.Hidden => L["Not asked"],
        UserFieldRegistration.Optional => L["Optional · {0}", StepText(field.Step)],
        _ => L["Required · {0}", StepText(field.Step)],
    };

    private string StepText(UserFieldStep step) => L[step == UserFieldStep.Account ? "Account" : "Personal data"];

    private static string ProfileText(UserFieldProfile profile) => profile switch
    {
        UserFieldProfile.Editable => "Editable",
        UserFieldProfile.ReadOnly => "Read only",
        _ => "Hidden",
    };

    private IReadOnlyList<string> TakenKeys => [.. (_fields ?? []).Select(f => f.Field.Key)];

    private async Task AddAsync()
    {
        if (await UserFieldDialog.ShowAsync(Dialogs, L, null, TakenKeys))
        {
            await LoadAsync();
        }
    }

    private async Task EditAsync(UserFieldAdminDto field)
    {
        if (await UserFieldDialog.ShowAsync(Dialogs, L, field, TakenKeys))
        {
            await LoadAsync();
        }
    }

    private Task DroppedAsync(MudItemDropInfo<UserFieldAdminDto> drop) => MoveAsync(drop.Item!, drop.IndexInZone);

    // the menu's way to reorder, for the keyboard and screen readers
    private async Task MoveAsync(UserFieldAdminDto field, int index)
    {
        var order = Active.Where(f => f.Field.Key != field.Field.Key).ToList();
        order.Insert(Math.Clamp(index, 0, order.Count), field);
        _reordering = true;
        var before = _fields;
        _fields = [.. order, .. Archived];
        try
        {
            if (!await Snackbar.RunAsync(() => Api.ReorderAsync([.. order.Select(f => f.Field.Key)])))
            {
                _fields = before;
            }
        }
        finally
        {
            _reordering = false;
        }
    }

    private async Task ResetAsync(UserFieldAdminDto field)
    {
        if (await Dialogs.ConfirmAsync(L["Reset to the code's values"], L["{0} gets the values of the code again; the changes made here are lost.", Label(field)],
                L["Reset"], L["Cancel"], Icons.Material.Outlined.Restore)
            && await Snackbar.RunAsync(() => Api.ResetAsync(field.Field.Key), L["Saved"]))
        {
            await LoadAsync();
        }
    }

    private async Task ArchiveAsync(UserFieldAdminDto field)
    {
        if (await Dialogs.ConfirmAsync(L["Delete {0}?", Label(field)], L["The field disappears; stored values stay and it can be restored."],
                L["Delete"], L["Cancel"], Icons.Material.Outlined.Delete)
            && await Snackbar.RunAsync(() => Api.ArchiveAsync(field.Field.Key)))
        {
            await LoadAsync();
        }
    }

    private async Task RestoreAsync(UserFieldAdminDto field)
    {
        if (await Snackbar.RunAsync(() => Api.RestoreAsync(field.Field.Key)))
        {
            await LoadAsync();
        }
    }

    private async Task DeleteValuesAsync(UserFieldAdminDto field)
    {
        if (!await UserFieldValuesDeletion.ConfirmAsync(Dialogs, L, field.Field.Key, Label(field)))
        {
            return;
        }

        var deleted = 0;
        if (await Snackbar.RunAsync(async () => deleted = await Api.DeleteValuesAsync(field.Field.Key)))
        {
            Snackbar.Add(L["{0} values deleted.", deleted], Severity.Success);
            await LoadAsync();
        }
    }

    private string Label(UserFieldAdminDto field) => L[UserFieldValues.PlainLabel(field.Field.Label)];
}
