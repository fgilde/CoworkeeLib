using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Components.Editors;
using Coworkee.Client.Blazor.Components.Mail;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Pdf;
using Coworkee.Contracts.Pdf;
using Coworkee.Contracts.Realtime;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using MudBlazor;

namespace Coworkee.Client.Blazor.Pages.Admin;

/// <summary>
/// Edits a PDF template: body, header, footer and test data in code editors, paper and margins, with a live preview rendered by the server after every
/// change. A save by another administrator reloads the template unless this one has unsaved changes.
/// </summary>
public partial class PdfTemplateDetail : IDisposable
{
    internal const int PreviewDelayMilliseconds = 800;

    private const string Placeholder = @"\{\{.*?\}\}";

    private readonly Form _form = new();
    private PdfTemplateDto? _template;
    private SavePdfTemplateRequest? _saved;
    private List<BreadcrumbItem> _breadcrumbs = [];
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

    [Inject] private IPdfApi Api { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private Navigation.CoworkeePages Links { get; set; } = null!;

    [Inject] private NavigationManager Navigation { get; set; } = null!;

    [Parameter] public string Key { get; set; } = string.Empty;

    private bool Dirty => _saved is not null && !Same(_form.ToRequest(_template!.Kind), _saved);

    private (string Label, Func<double> Get, Action<double> Set)[] Margins =>
    [
        ("Top margin", () => _form.MarginTop, v => _form.MarginTop = v), ("Bottom margin", () => _form.MarginBottom, v => _form.MarginBottom = v),
        ("Left margin", () => _form.MarginLeft, v => _form.MarginLeft = v), ("Right margin", () => _form.MarginRight, v => _form.MarginRight = v),
    ];

    protected override async Task OnParametersSetAsync()
    {
        _breadcrumbs = [new BreadcrumbItem(L["PDF templates"], Links.Href("/admin/pdf/templates")), new BreadcrumbItem(Key, null, disabled: true)];
        await Snackbar.RunAsync(async () => _available = (await Api.GetStatusAsync()).Available);
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        if (!await Snackbar.RunAsync(async () => _template = await Api.GetTemplateAsync(Key)) || _template is null)
        {
            return;
        }

        _form.From(_template);
        _saved = _form.ToRequest(_template.Kind);
        _completions =
        [
            .. _template.Variables.Where(v => !v.IsList).Select(v => new CodeCompletion(v.Name, $"{{{{ {v.Expression()} }}}}", v.Type)),
            new("if", "{{ if $1 }}", Snippet: true),
            new("else", "{{ else }}"),
            new("end", "{{ end }}"),
            new("for", "{{ for item in $1 }}", Snippet: true),
        ];
        await PreviewAsync();
    }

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
        if (!_available || _template is null)
        {
            return;
        }

        _rendering = true;
        StateHasChanged();
        try
        {
            var file = await Api.PreviewAsync(_form.ToRequest(_template.Kind));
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
            Snackbar.Add(L["Another administrator changed a PDF template. Saving keeps your version."], Severity.Info);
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

        public PdfPaperSize Paper { get; set; }

        public bool Landscape { get; set; }

        public double MarginTop { get; set; }

        public double MarginBottom { get; set; }

        public double MarginLeft { get; set; }

        public double MarginRight { get; set; }

        public void From(PdfTemplateDto template)
        {
            (DisplayName, Body, Header, Footer, SampleData) = (template.DisplayName, template.Body, template.Header, template.Footer, template.SampleData);
            (Paper, Landscape, MarginTop, MarginBottom, MarginLeft, MarginRight) =
                (template.Page.Paper, template.Page.Landscape, template.Page.MarginTop, template.Page.MarginBottom, template.Page.MarginLeft, template.Page.MarginRight);
        }

        public SavePdfTemplateRequest ToRequest(PdfTemplateKind kind) => new(DisplayName, kind, Body, Blank(Header), Blank(Footer),
            new PdfPageSettings(Paper, Landscape, MarginTop, MarginBottom, MarginLeft, MarginRight), Blank(SampleData));

        private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;
    }
}
