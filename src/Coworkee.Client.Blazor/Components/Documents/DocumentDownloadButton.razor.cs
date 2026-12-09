using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Pdf;
using Coworkee.Contracts.Data;
using Coworkee.Contracts.Pdf;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.Components.Documents;

/// <summary>
/// "Download as…": a menu of the set's document templates × formats (PDF, Word, HTML) that downloads the document of <see cref="Key"/>, or of every record
/// of <see cref="Keys"/> as a ZIP (or one merged PDF). Shows nothing while the set has no templates, the user may not view it or the app has no Pdf module;
/// the menu picks up changed templates when it opens. For detail pages: <c>&lt;DocumentDownloadButton EntitySet="Shipments" Key="@Id.ToString()" /&gt;</c>.
/// </summary>
public partial class DocumentDownloadButton : IDisposable
{
    private DocumentOptionsDto? _options;
    private bool _busy;
    private string? _loaded;

    [Inject] private PdfExports Exports { get; set; } = null!;

    [Inject] private IPdfApi Api { get; set; } = null!;

    [Inject] private FileDownloader Downloader { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Parameter, EditorRequired] public string EntitySet { get; set; } = string.Empty;

    /// <summary>The record's key, e.g. its id.</summary>
    [Parameter] public string? Key { get; set; }

    /// <summary>Several records instead of <see cref="Key"/>: one file per record in a ZIP, or for PDF one merged file.</summary>
    [Parameter] public IReadOnlyCollection<string>? Keys { get; set; }

    /// <summary>An icon button (rows of a table) instead of a button with <see cref="Text"/>.</summary>
    [Parameter] public bool IconOnly { get; set; }

    /// <summary>The button's text; default "Download as…".</summary>
    [Parameter] public string? Text { get; set; }

    [Parameter] public Variant Variant { get; set; } = Variant.Outlined;

    [Parameter] public Color Color { get; set; } = Color.Default;

    [Parameter] public Size Size { get; set; } = Size.Small;

    [Parameter] public string? Class { get; set; }

    private string TestId => Keys is null ? "document-download" : "document-download-selected";

    protected override void OnInitialized() => Exports.Changed += Reload;

    protected override async Task OnParametersSetAsync()
    {
        if (_loaded != EntitySet)
        {
            _loaded = EntitySet;
            _options = await Exports.DocumentsAsync(EntitySet);
        }
    }

    // a template saved or deleted elsewhere: the button shows or hides at once, the menu lists it from its next opening
    private void Reload() => _ = InvokeAsync(async () =>
    {
        _options = await Exports.DocumentsAsync(EntitySet);
        StateHasChanged();
    });

    private bool _open;

    private async Task OpenChangedAsync(bool open)
    {
        _open = open;
        if (open)
        {
            _options = await Exports.DocumentsAsync(EntitySet);
        }
    }

    private async Task DownloadAsync(string template, ExportFileFormat format, bool merge)
    {
        if (Keys is { } keys && _options is { MaxBulk: > 0 } options && keys.Count > options.MaxBulk)
        {
            Snackbar.Add(L["Choose at most {0} records.", options.MaxBulk], Severity.Warning);
            return;
        }

        _busy = true;
        try
        {
            await Snackbar.RunAsync(async () =>
            {
                var file = Keys is { } many
                    ? await Api.DownloadDocumentsAsync(EntitySet, new DocumentsRequest([.. many], template, format, merge))
                    : await Api.DownloadDocumentAsync(EntitySet, Key ?? string.Empty, template, format);
                await Downloader.DownloadAsync(file.Name, file.ContentType, file.Content);
            });
        }
        finally
        {
            _busy = false;
        }
    }

    internal static string FormatName(ExportFileFormat format) => format switch
    {
        ExportFileFormat.Docx => "Word",
        ExportFileFormat.Html => "HTML",
        _ => format.ToString().ToUpperInvariant(),
    };

    internal static string Icon(ExportFileFormat format) => format switch
    {
        ExportFileFormat.Pdf => Icons.Material.Outlined.PictureAsPdf,
        ExportFileFormat.Docx => Icons.Material.Outlined.Article,
        _ => Icons.Material.Outlined.Code,
    };

    public void Dispose() => Exports.Changed -= Reload;
}
