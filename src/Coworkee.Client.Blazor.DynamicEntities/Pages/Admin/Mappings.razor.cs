using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.DynamicEntities.Api;
using Coworkee.Client.Blazor.DynamicEntities.Components.Admin;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.DynamicEntities;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.DynamicEntities.Pages.Admin;

/// <summary>The mappings of the installation; changes of other administrators show at once.</summary>
public partial class Mappings
{
    private IReadOnlyList<DynamicMappingDto>? _mappings;

    [Inject] private IDynamicEntitiesApi Api { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    protected override Task OnInitializedAsync() => LoadAsync();

    private async Task LoadAsync()
    {
        await Snackbar.RunAsync(async () => _mappings = [.. (await Api.GetMappingsAsync()).OrderBy(m => m.Title, StringComparer.CurrentCultureIgnoreCase)]);
        _mappings ??= [];
    }

    private async Task AddAsync()
    {
        if (await MappingDialog.ShowAsync(Dialogs, L, null) is not null)
        {
            await LoadAsync();
        }
    }

    private async Task EditAsync(DynamicMappingDto mapping)
    {
        if (await MappingDialog.ShowAsync(Dialogs, L, mapping) is not null)
        {
            await LoadAsync();
        }
    }

    private async Task DeleteAsync(DynamicMappingDto mapping)
    {
        if (!await Dialogs.ConfirmAsync(L["Delete {0}?", mapping.Title], L["Records transferred with it stay as they are."], L["Delete"], L["Cancel"], Icons.Material.Outlined.Delete))
        {
            return;
        }

        try
        {
            await Api.DeleteMappingAsync(mapping.Id);
            await LoadAsync();
        }
        catch (ApiException exception)
        {
            Snackbar.Add(L[exception.Message], Severity.Error);
        }
    }
}
