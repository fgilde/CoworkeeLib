using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Data;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using MudBlazor.Extensions.Components;

namespace Coworkee.Client.Blazor.Components.Data.Import;

/// <summary>Uploads the file (also a PDF or picture when the server reads them); for text files the detected separator, encoding and header can be corrected.</summary>
public partial class ImportFileStep
{
    private const long MaxBytes = 20 * 1024 * 1024;
    private static readonly string[] Sheets = [".csv", ".txt", ".tsv", ".xlsx", ".json"];
    private static readonly string[] Encodings = ["utf-8", "windows-1252", "iso-8859-1", "utf-16"];
    private bool _busy;
    private bool _reading;

    [Parameter, EditorRequired] public ImportWizardState State { get; set; } = null!;

    [Parameter] public EventCallback Changed { get; set; }

    // PDFs and pictures when the server reads them (Coworkee.Extraction with an AI model)
    private bool ReadsDocuments => State.Target.DocumentExtensions is { Count: > 0 };

    private string[] Extensions => [.. Sheets, .. State.Target.DocumentExtensions ?? []];

    [Inject] private IDataTransferApi Api { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    private async Task UploadAsync(UploadableFile? file)
    {
        if (file is null)
        {
            return;
        }

        if (file.Data is not { Length: > 0 } data || data.Length > MaxBytes)
        {
            Snackbar.Add(L["At most 20 MB. The first row names the columns."], Severity.Warning);
            return;
        }

        _reading = State.Target.DocumentExtensions?.Contains(Path.GetExtension(file.FileName), StringComparer.OrdinalIgnoreCase) == true;
        await RunAsync(async () =>
        {
            await using var stream = new MemoryStream(data);
            State.Apply(await Api.UploadAsync(State.Target.EntitySet, stream, file.FileName));
        });
    }

    private Task ReadAgainAsync(ImportParseOptions options) =>
        RunAsync(async () => State.Apply(await Api.ReadAgainAsync(State.Sheet!.JobId, options)));

    private async Task RunAsync(Func<Task> action)
    {
        _busy = true;
        try
        {
            await Snackbar.RunAsync(action);
        }
        finally
        {
            _busy = false;
            _reading = false;
            await InvokeAsync(StateHasChanged);
            await Changed.InvokeAsync();
        }
    }
}
