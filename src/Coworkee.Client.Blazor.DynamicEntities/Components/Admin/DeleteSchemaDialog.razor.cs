using System.Text.Json;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Data;
using Coworkee.Client.Blazor.DynamicEntities.Api;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts;
using Coworkee.Contracts.DynamicEntities;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using MudBlazor.Extensions;

namespace Coworkee.Client.Blazor.DynamicEntities.Components.Admin;

/// <summary>
/// Deletes an archived schema for good: what goes (records, files, records that belong to them, of every tenant), what keeps it, an export of
/// the schema before, and the key typed again. The result is the key of the job that deletes it.
/// </summary>
public partial class DeleteSchemaDialog
{
    private DynamicSchemaDeletionDto? _deletion;
    private string? _typed;
    private string? _problem;
    private bool _deleting;

    [CascadingParameter] private IMudDialogInstance Dialog { get; set; } = null!;

    [Inject] private IDynamicEntitiesApi Api { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private FileDownloader Downloads { get; set; } = null!;

    [Parameter] public string Key { get; set; } = string.Empty;

    /// <summary>Opens the dialog; the key of the job once the deletion started, else null.</summary>
    public static async Task<Guid?> ShowAsync(IDialogService dialogs, CoworkeeLocalizer l, string key, string title)
    {
        var dialog = await dialogs.ShowExAsync<DeleteSchemaDialog>(l["Delete {0} for good?", title], new DialogParameters { [nameof(Key)] = key }, EditDialogExtensions.Small());
        return await dialog.Result is { Canceled: false, Data: Guid job } ? job : null;
    }

    protected override async Task OnInitializedAsync()
    {
        try
        {
            _deletion = await Api.GetDeletionAsync(Key);
        }
        catch (ApiException exception)
        {
            _problem = SchemaTexts.Describe(exception, L);
        }
    }

    private string Text(DynamicProblemDto blocker) => blocker.Code switch
    {
        "dynamic.not_archived" => L["Only an archived schema can be deleted for good. Archive it first."],
        "dynamic.declared_in_code" => L["The app declares the schema in its code: it would come back at the next start. Remove it from the code first."],
        "dynamic.referenced" => L["The schema {0} refers to its records.", blocker.Name ?? string.Empty],
        "dynamic.used.mapping" => L["The mapping {0} reads or writes its records.", blocker.Name ?? string.Empty],
        "dynamic.used.api-binding" => L["The API binding {0} sends its records.", blocker.Name ?? string.Empty],
        "dynamic.job_running" => L["A job on the records of the schema waits or runs. Wait until it is done."],
        _ => L[blocker.Message],
    };

    private async Task ExportAsync()
    {
        try
        {
            var export = await Api.ExportAsync([Key]);
            await Downloads.DownloadAsync($"schema-{Key}.json", "application/json", JsonSerializer.Serialize(export, CoworkeeJson.Web));
        }
        catch (ApiException exception)
        {
            _problem = SchemaTexts.Describe(exception, L);
        }
    }

    private async Task DeleteAsync()
    {
        (_deleting, _problem) = (true, null);
        try
        {
            Dialog.Close(DialogResult.Ok(await Api.DeleteSchemaAsync(Key, _typed ?? string.Empty)));
        }
        catch (ApiException exception)
        {
            _problem = SchemaTexts.Describe(exception, L);
            try
            {
                // what keeps it now: shown again
                _deletion = await Api.GetDeletionAsync(Key);
            }
            catch (ApiException)
            {
                // the problem above says enough
            }
        }
        finally
        {
            _deleting = false;
        }
    }
}
