using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.ExternalApis.Api;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.ExternalApis;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using MudBlazor;
using MudBlazor.Extensions;

namespace Coworkee.Client.Blazor.ExternalApis.Components;

/// <summary>Operations from an OpenAPI or Swagger document, pasted or read from a file.</summary>
public partial class ImportDialog
{
    private const long MostBytes = 5_000_000;

    private Guid _connectionId;
    private string? _document;
    private string? _problem;
    private bool _busy;

    [CascadingParameter] private IMudDialogInstance Dialog { get; set; } = null!;

    [Inject] private IExternalApisApi Api { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Parameter] public IReadOnlyList<ExternalApiConnectionDto> Connections { get; set; } = [];

    public static async Task<ExternalApiImportResultDto?> ShowAsync(IDialogService dialogs, CoworkeeLocalizer l, IReadOnlyList<ExternalApiConnectionDto> connections)
    {
        var dialog = await dialogs.ShowExAsync<ImportDialog>(l["Import OpenAPI"], new DialogParameters { [nameof(Connections)] = connections }, await EditDialogExtensions.SideSheetAsync());
        return await dialog.Result is { Canceled: false, Data: ExternalApiImportResultDto result } ? result : null;
    }

    protected override void OnInitialized() => _connectionId = Connections.FirstOrDefault()?.Id ?? Guid.Empty;

    private async Task ReadAsync(IBrowserFile? file)
    {
        _problem = null;
        if (file is null)
        {
            return;
        }

        try
        {
            using var reader = new StreamReader(file.OpenReadStream(MostBytes));
            _document = await reader.ReadToEndAsync();
        }
        catch (IOException)
        {
            _problem = L["The file is larger than 5 MB."];
        }
    }

    private async Task ImportAsync()
    {
        _busy = true;
        _problem = null;
        try
        {
            Dialog.Close(DialogResult.Ok(await Api.ImportAsync(new ExternalApiImportRequest(_connectionId, _document!))));
        }
        catch (ApiException exception)
        {
            _problem = L[exception.Message];
        }

        _busy = false;
    }
}
