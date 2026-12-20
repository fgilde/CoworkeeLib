using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Extraction;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts.DynamicEntities;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.DynamicEntities.Components;

/// <summary>
/// The toolbar button of a list that imports records from documents: shown when the schema has properties read from documents, the user may
/// create and import records, and the app has the extraction with an AI model the user may run.
/// </summary>
public partial class DocumentImportButton
{
    private bool _shown;

    [Inject] private PermissionStore Permissions { get; set; } = null!;

    [Inject] private IExtractionApi Extraction { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Parameter, EditorRequired] public DynamicSchemaDescriptionDto Schema { get; set; } = null!;

    [Parameter] public Guid? OwnerId { get; set; }

    protected override async Task OnParametersSetAsync()
    {
        try
        {
            _shown = DocumentImportDialog.Offered(Schema) && await Permissions.HasAsync(Schema.Permissions.Create) && await Permissions.HasAsync(Schema.Permissions.Import)
                && await Extraction.StatusAsync() is { Ai: true, CanRun: true, CanView: true };
        }
        catch (ApiException)
        {
            // an app without the extraction module answers 404
            _shown = false;
        }
    }

    private Task OpenAsync() => DocumentImportDialog.ShowAsync(Dialogs, L, Schema, OwnerId);
}
