using Microsoft.Extensions.DependencyInjection;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Data;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using MudBlazor.Extensions;

namespace Coworkee.Client.Blazor.Components.Exports;

/// <summary>A whole set's export: format, PDF template, columns and file name; closes with the export query, to run or to schedule.</summary>
public partial class ExportSetDialog
{
    private ExportFileFormat _format = ExportFileFormat.Xlsx;
    private string? _fileName;
    private string? _template;
    private HashSet<string> _columns = [];
    private Contracts.Pdf.PdfStatusDto _pdf = new(false, []);

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private IServiceProvider Services { get; set; } = null!;

    [CascadingParameter] private IMudDialogInstance Dialog { get; set; } = null!;

    [Parameter, EditorRequired] public string EntitySet { get; set; } = string.Empty;

    /// <summary>The set's name as shown, the default file name.</summary>
    [Parameter] public string? Name { get; set; }

    [Parameter] public IReadOnlyList<string> Fields { get; set; } = [];

    protected override async Task OnInitializedAsync()
    {
        _columns = [.. Fields];
        if (Services.GetService<Pdf.PdfExports>() is { } pdf)
        {
            _pdf = await pdf.GetAsync();
            _template = _pdf.ListTemplates.FirstOrDefault()?.Key;
        }
    }

    private string Label(string field) => L[EnumLabels.Humanize(field)];

    // PDF, Word and HTML render a list template of the Pdf module
    private IEnumerable<ExportFileFormat> TemplateFormats => _pdf.ListTemplates.Count == 0 ? [] : _pdf.Offered;

    internal static bool FromTemplate(ExportFileFormat format) => format is ExportFileFormat.Pdf or ExportFileFormat.Docx or ExportFileFormat.Html;

    private void Toggle(string field, bool on)
    {
        if (on)
        {
            _columns.Add(field);
        }
        else
        {
            _columns.Remove(field);
        }
    }

    // every column is the export's default (no columns parameter): a schedule then takes columns the set gets later too
    private void Close(bool schedule)
    {
        var fileName = string.IsNullOrWhiteSpace(_fileName) ? null : _fileName.Trim();
        var columns = _columns.Count == Fields.Count ? [] : Fields.Where(_columns.Contains).Select(f => (f, (string?)null)).ToList();
        var query = ExportQueries.Of(_format, new ODataQuery(), columns, fileName, FromTemplate(_format) ? _template : null);
        Dialog.Close(DialogResult.Ok(new ExportSetChoice(query, fileName, schedule)));
    }

    /// <summary>The export the user chose, or null when he cancelled.</summary>
    public static async Task<ExportSetChoice?> ShowAsync(IDialogService dialogs, string title, string entitySet, string name, IReadOnlyList<string> fields)
    {
        var dialog = await dialogs.ShowExAsync<ExportSetDialog>(title, new DialogParameters<ExportSetDialog>
        {
            { d => d.EntitySet, entitySet }, { d => d.Name, name }, { d => d.Fields, fields },
        }, EditDialogExtensions.Small());
        var result = await dialog.Result;
        return result is { Canceled: false, Data: ExportSetChoice choice } ? choice : null;
    }
}

/// <summary>An export query (format, columns, file name, template) and whether it is to be scheduled instead of run now.</summary>
public sealed record ExportSetChoice(string Query, string? FileName, bool Schedule);
