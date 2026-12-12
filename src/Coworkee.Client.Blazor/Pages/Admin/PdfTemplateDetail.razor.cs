using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Components.Editors;
using Coworkee.Client.Blazor.Components.Mail;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Pdf;
using Coworkee.Contracts.Data;
using Coworkee.Contracts.Mailing;
using Coworkee.Contracts.Pdf;
using Coworkee.Contracts.Realtime;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using MudBlazor;

namespace Coworkee.Client.Blazor.Pages.Admin;

/// <summary>
/// Edits a document template: body, header, footer and test data in code editors, paper and margins, the data set a document template renders records of,
/// with a live preview rendered by the server after every change (PDF, HTML without Gotenberg), from the test data or a real record. A save by another
/// administrator reloads the template unless this one has unsaved changes.
/// </summary>
public partial class PdfTemplateDetail : IDisposable
{
    internal const int PreviewDelayMilliseconds = 800;

    private const string Placeholder = @"\{\{.*?\}\}";

    private readonly Form _form = new();
    private PdfTemplateDto? _template;
    private SavePdfTemplateRequest? _saved;
    private IReadOnlyList<CodeCompletion> _completions = [];
    private List<string> _errors = [];
    private MemoryStream? _preview;
    private int _previewVersion;
    private string? _previewError;
    private bool _available = true;
    private bool _rendering;
    private bool _busy;
    private int _tab;
    private CancellationTokenSource? _debounce;
    private IReadOnlyList<DocumentSetDto> _sets = [];
    private string? _autoSample;
    private string? _previewSet;
    private DocumentRecordDto? _previewRecord;

    [Inject] private IPdfApi Api { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private Navigation.CoworkeePages Links { get; set; } = null!;

    [Inject] private NavigationManager Navigation { get; set; } = null!;

    [Parameter] public string Key { get; set; } = string.Empty;

    [Inject] private Ai.AssistantSurface Surface { get; set; } = null!;

    private IDisposable? _record;

    // read_page knows "this one"
    protected override void OnInitialized() => _record = Surface.ShowRecord("PdfTemplates", () => Key);

    private bool Dirty => _saved is not null && !Same(_form.ToRequest(_template!.Kind), _saved);

    // the preview is narrow: the page itself, without the thumbnail column of the PDF viewer
    private static readonly IDictionary<string, object> PreviewViewer = new Dictionary<string, object> { [nameof(MudBlazor.Extensions.Components.MudExFileDisplayPdf.HideThumbnails)] = true };

    private ExportFileFormat PreviewFormat => _available ? ExportFileFormat.Pdf : ExportFileFormat.Html;

    // a template of one set previews its records; one of every set previews a record of the set chosen for it
    private string? RecordSet => _form.EntitySet is { } set && set != DocumentSets.Any ? set : _form.EntitySet == DocumentSets.Any ? _previewSet : null;

    private (string Label, Func<double> Get, Action<double> Set)[] Margins =>
    [
        ("Top margin", () => _form.MarginTop, v => _form.MarginTop = v), ("Bottom margin", () => _form.MarginBottom, v => _form.MarginBottom = v),
        ("Left margin", () => _form.MarginLeft, v => _form.MarginLeft = v), ("Right margin", () => _form.MarginRight, v => _form.MarginRight = v),
    ];

    protected override async Task OnParametersSetAsync()
    {
        await Snackbar.RunAsync(async () => _available = (await Api.GetStatusAsync()).Available);
        await LoadAsync();
        if (_template is { Kind: PdfTemplateKind.Document })
        {
            await Snackbar.RunAsync(async () => _sets = await Api.GetDocumentSetsAsync());
        }
    }

    private async Task LoadAsync()
    {
        if (!await Snackbar.RunAsync(async () => _template = await Api.GetTemplateAsync(Key)) || _template is null)
        {
            return;
        }

        _form.From(_template);
        _saved = _form.ToRequest(_template.Kind);
        (_autoSample, _previewRecord) = (_template.SampleData, null);
        _completions = Completions(_template.Variables);
        await PreviewAsync();
    }

    private static IReadOnlyList<CodeCompletion> Completions(IEnumerable<MailVariableDto> variables) =>
    [
        .. variables.Where(v => !v.IsList).Select(v => new CodeCompletion(v.Name, $"{{{{ {v.Expression()} }}}}", v.Type)),
        new("if", "{{ if $1 }}", Snippet: true),
        new("else", "{{ else }}"),
        new("end", "{{ end }}"),
        new("for", "{{ for item in $1 }}", Snippet: true),
    ];

    // another set: its fields become the placeholders, and its sample record the test data unless the administrator wrote own test data
    private async Task SetChangedAsync(string? set)
    {
        _form.EntitySet = set;
        _previewRecord = null;
        if (set is not null && set != DocumentSets.Any && await Api.GetDocumentSampleAsync(set).ContinueWith(t => t.IsCompletedSuccessfully ? t.Result : null) is { } sample)
        {
            if (string.IsNullOrWhiteSpace(_form.SampleData) || _form.SampleData == _autoSample)
            {
                _form.SampleData = _autoSample = sample.SampleData;
            }

            _completions = Completions(sample.Variables);
        }

        Change(() => { });
    }

    private async Task PreviewSetChangedAsync(string? set)
    {
        (_previewSet, _previewRecord) = (set, null);
        await PreviewAsync();
    }

    private async Task<IEnumerable<DocumentRecordDto>> SearchRecordsAsync(string? text, CancellationToken cancellationToken) =>
        RecordSet is { } set ? await Api.SearchRecordsAsync(set, text, cancellationToken).ContinueWith(t => t.IsCompletedSuccessfully ? t.Result : [], cancellationToken) : [];

    private async Task RecordChangedAsync(DocumentRecordDto? record)
    {
        _previewRecord = record;
        await PreviewAsync();
    }

    private string SetName(string? set) => set switch
    {
        null => L["None: the app's code renders it"],
        DocumentSets.Any => L["Every data set"],
        _ => L[_sets.FirstOrDefault(s => string.Equals(s.EntitySet, set, StringComparison.OrdinalIgnoreCase))?.Title ?? Contracts.Data.EnumLabels.Humanize(set)],
    };

    private void Change(Action change)
    {
        change();
        _debounce?.Cancel();
        _debounce?.Dispose();
        _debounce = new CancellationTokenSource();
        _ = PreviewLaterAsync(_debounce.Token);
    }

    private async Task PreviewLaterAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(PreviewDelayMilliseconds, cancellationToken);
            await InvokeAsync(PreviewAsync);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task PreviewAsync()
    {
        if (_template is null)
        {
            return;
        }

        _rendering = true;
        StateHasChanged();
        try
        {
            var record = RecordSet is { } set && _previewRecord is { } chosen ? (set, chosen.Key) : default((string Set, string Key)?);
            var file = await Api.PreviewAsync(_form.ToRequest(_template.Kind), record?.Set, record?.Key, PreviewFormat);
            (_preview, _previewError, _errors) = (new MemoryStream(file), null, []);
            _previewVersion++;
        }
        catch (ApiException exception)
        {
            (_previewError, _errors) = (L["The preview could not be rendered."], Describe(exception));
        }
        catch (HttpRequestException)
        {
            (_previewError, _errors) = (L["The preview could not be rendered."], []);
        }
        finally
        {
            _rendering = false;
            StateHasChanged();
        }
    }

    private async Task SaveAsync()
    {
        _busy = true;
        _errors = [];
        try
        {
            await Api.SaveTemplateAsync(Key, _form.ToRequest(_template!.Kind));
            Snackbar.Add(L["Saved"], Severity.Success);
            _template = await Api.GetTemplateAsync(Key);
            _saved = _form.ToRequest(_template.Kind);
        }
        catch (ApiException exception)
        {
            _errors = Describe(exception);
        }
        finally
        {
            _busy = false;
        }
    }

    private async Task ResetAsync()
    {
        var name = L[_template!.DisplayName];
        var (title, message, action, icon) = _template.IsCode
            ? (L["Reset to default"], L["Reset {0}? Your changes are lost.", name], L["Reset"], Icons.Material.Outlined.SettingsBackupRestore)
            : (L["Delete"], L["Delete {0}? This cannot be undone.", name], L["Delete"], Icons.Material.Outlined.DeleteForever);
        if (!await Dialogs.ConfirmAsync(title, message, action, L["Cancel"], icon))
        {
            return;
        }

        _busy = true;
        try
        {
            if (!await Snackbar.RunAsync(() => Api.DeleteTemplateAsync(Key)))
            {
                return;
            }

            if (_template.IsCode)
            {
                await LoadAsync();
            }
            else
            {
                _saved = null;
                Navigation.NavigateTo(Links.Href("/admin/pdf/templates") ?? string.Empty);
            }
        }
        finally
        {
            _busy = false;
        }
    }

    // another session saved, reset or deleted a template: this one follows unless it has changes of its own
    private async Task ChangedElsewhereAsync(RealtimeEnvelope envelope)
    {
        if (_busy || _template is null)
        {
            return;
        }

        if (Dirty)
        {
            Snackbar.Add(L["Another administrator changed a document template. Saving keeps your version."], Severity.Info);
            return;
        }

        var before = _saved;
        var current = await Api.GetTemplateAsync(Key).ContinueWith(t => t.IsCompletedSuccessfully ? t.Result : null);
        if (current is null)
        {
            return;
        }

        _template = current;
        _form.From(current);
        _saved = _form.ToRequest(current.Kind);
        if (before is null || !Same(before, _saved))
        {
            await PreviewAsync();
        }

        StateHasChanged();
    }

    private async Task ConfirmLeaveAsync(LocationChangingContext context)
    {
        if (Dirty && !await Dialogs.ConfirmAsync(L["Unsaved changes"], L["Leave without saving? Your changes to this template are lost."], L["Leave"], L["Stay"],
                Icons.Material.Outlined.EditNote))
        {
            context.PreventNavigation();
        }
    }

    private static bool Same(SavePdfTemplateRequest a, SavePdfTemplateRequest b) =>
        a with { Page = null } == b with { Page = null } && a.Page == b.Page;

    private static List<string> Describe(ApiException exception) => exception.Errors is { Count: > 0 } errors
        ? errors.SelectMany(e => e.Value).SelectMany(v => v.Split('\n', StringSplitOptions.RemoveEmptyEntries)).ToList()
        : [exception.Message];

    public void Dispose()
    {
        _record?.Dispose();
        _debounce?.Cancel();
        _debounce?.Dispose();
    }

    private sealed class Form
    {
        public string DisplayName { get; set; } = string.Empty;

        public string Body { get; set; } = string.Empty;

        public string? Header { get; set; }

        public string? Footer { get; set; }

        public string? SampleData { get; set; }

        public string? EntitySet { get; set; }

        public PdfPaperSize Paper { get; set; }

        public bool Landscape { get; set; }

        public double MarginTop { get; set; }

        public double MarginBottom { get; set; }

        public double MarginLeft { get; set; }

        public double MarginRight { get; set; }

        public void From(PdfTemplateDto template)
        {
            (DisplayName, Body, Header, Footer, SampleData, EntitySet) = (template.DisplayName, template.Body, template.Header, template.Footer, template.SampleData, template.EntitySet);
            (Paper, Landscape, MarginTop, MarginBottom, MarginLeft, MarginRight) =
                (template.Page.Paper, template.Page.Landscape, template.Page.MarginTop, template.Page.MarginBottom, template.Page.MarginLeft, template.Page.MarginRight);
        }

        public SavePdfTemplateRequest ToRequest(PdfTemplateKind kind) => new(DisplayName, kind, Body, Blank(Header), Blank(Footer),
            new PdfPageSettings(Paper, Landscape, MarginTop, MarginBottom, MarginLeft, MarginRight), Blank(SampleData), kind == PdfTemplateKind.Document ? EntitySet : null);

        private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;
    }
}
