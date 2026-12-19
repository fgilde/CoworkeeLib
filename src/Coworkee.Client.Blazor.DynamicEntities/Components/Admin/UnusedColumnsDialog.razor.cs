using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.DynamicEntities.Api;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.DynamicEntities;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using MudBlazor.Extensions;

namespace Coworkee.Client.Blazor.DynamicEntities.Components.Admin;

/// <summary>The columns of a schema's table that no version uses, each with the records that lose a value when it goes; removes the chosen ones.</summary>
public partial class UnusedColumnsDialog
{
    private IReadOnlyList<UnusedColumnDto>? _columns;
    private readonly HashSet<Guid> _chosen = [];
    private string? _problem;
    private bool _removing;

    [CascadingParameter] private IMudDialogInstance Dialog { get; set; } = null!;

    [Inject] private IDynamicEntitiesApi Api { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Parameter] public string Key { get; set; } = string.Empty;

    /// <summary>Opens the dialog; true once columns were removed.</summary>
    public static async Task<bool> ShowAsync(IDialogService dialogs, CoworkeeLocalizer l, string key)
    {
        var dialog = await dialogs.ShowExAsync<UnusedColumnsDialog>(l["Remove unused columns"], new DialogParameters { [nameof(Key)] = key }, EditDialogExtensions.Small());
        return await dialog.Result is { Canceled: false };
    }

    protected override async Task OnInitializedAsync()
    {
        try
        {
            _columns = await Api.GetUnusedColumnsAsync(Key);
        }
        catch (ApiException exception)
        {
            _problem = SchemaTexts.Describe(exception, L);
        }
    }

    private async Task RemoveAsync()
    {
        (_removing, _problem) = (true, null);
        try
        {
            await Api.RemoveColumnsAsync(Key, new RemoveColumnsRequest([.. _chosen]));
            Dialog.Close(DialogResult.Ok(true));
        }
        catch (ApiException exception)
        {
            _problem = SchemaTexts.Describe(exception, L);
        }
        finally
        {
            _removing = false;
        }
    }
}
