using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.DynamicEntities;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using MudBlazor.Extensions;

namespace Coworkee.Client.Blazor.DynamicEntities.Components;

/// <summary>Records "as" the target set of a mapping: read-only, computed on the server, nothing is written.</summary>
public partial class MappingViewDialog
{
    private DynamicMappingViewDto? _view;
    private string? _problem;

    [CascadingParameter] private IMudDialogInstance Dialog { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private Api.IDynamicEntitiesApi Api { get; set; } = null!;

    [Parameter, EditorRequired] public DynamicMappingDto Mapping { get; set; } = null!;

    /// <summary>The records to show; null: the first ones the user sees.</summary>
    [Parameter] public IReadOnlyList<Guid>? Ids { get; set; }

    public static async Task ShowAsync(IDialogService dialogs, CoworkeeLocalizer l, DynamicMappingDto mapping, IReadOnlyList<Guid>? ids)
    {
        var dialog = await dialogs.ShowExAsync<MappingViewDialog>(l["View as: {0}", l[mapping.Title]],
            new DialogParameters { [nameof(Mapping)] = mapping, [nameof(Ids)] = ids }, await EditDialogExtensions.SideSheetAsync());
        await dialog.Result;
    }

    protected override async Task OnInitializedAsync()
    {
        try
        {
            _view = await Api.ViewMappingAsync(Mapping.Id, Ids);
        }
        catch (ApiException exception)
        {
            (_view, _problem) = (new DynamicMappingViewDto([], []), L[exception.Message]);
        }
    }
}
