using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.DynamicEntities.Api;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.DynamicEntities;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using MudBlazor;
using MudBlazor.Extensions;

namespace Coworkee.Client.Blazor.DynamicEntities.Components.Admin;

/// <summary>Brings the schemas of an export file into this installation and shows what became of each: created, versions added, a draft, unchanged or failed.</summary>
public partial class SchemaImportDialog
{
    /// <summary>The largest file read: 500 properties per version are far below it.</summary>
    private const long MaxSize = 20 * 1024 * 1024;

    private IReadOnlyList<DynamicSchemaImportResult>? _results;
    private string? _problem;
    private bool _busy;

    [CascadingParameter] private IMudDialogInstance Dialog { get; set; } = null!;

    [Inject] private IDynamicEntitiesApi Api { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    /// <summary>Opens the dialog; true once a file was imported.</summary>
    public static async Task<bool> ShowAsync(IDialogService dialogs, CoworkeeLocalizer l)
    {
        var dialog = await dialogs.ShowExAsync<SchemaImportDialog>(l["Import"], [], EditDialogExtensions.Small());
        return await dialog.Result is { Canceled: false, Data: true };
    }

    private static Color OutcomeColor(DynamicSchemaImportOutcome outcome) => outcome switch
    {
        DynamicSchemaImportOutcome.Failed => Color.Error,
        DynamicSchemaImportOutcome.Draft => Color.Warning,
        DynamicSchemaImportOutcome.Unchanged => Color.Default,
        _ => Color.Success,
    };

    private async Task ImportAsync(IBrowserFile? file)
    {
        if (file is null)
        {
            return;
        }

        (_busy, _problem) = (true, null);
        try
        {
            using var reader = new StreamReader(file.OpenReadStream(MaxSize));
            _results = await Api.ImportAsync(await reader.ReadToEndAsync());
        }
        catch (ApiException exception)
        {
            _problem = SchemaTexts.Describe(exception, L);
        }
        catch (IOException)
        {
            _problem = L["The file is too large."];
        }
        finally
        {
            _busy = false;
        }
    }
}
