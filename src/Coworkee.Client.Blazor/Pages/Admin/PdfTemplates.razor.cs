using System.ComponentModel.DataAnnotations;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Pdf;
using Coworkee.Contracts.Pdf;
using Coworkee.Contracts.Realtime;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using MudBlazor.Extensions.Components.ObjectEdit;
using MudBlazor.Extensions.Components.ObjectEdit.Options;

namespace Coworkee.Client.Blazor.Pages.Admin;

/// <summary>The document templates of the tenant: those of the app (default or changed) and own ones; live, a change in any session shows at once.</summary>
public partial class PdfTemplates : IDisposable
{
    internal const string ListTemplate = "Data.List";

    internal static readonly string Topic = RealtimeTopics.Type("PdfTemplate");

    private IReadOnlyList<PdfTemplateSummaryDto> _templates = [];
    private PdfStatusDto? _status;
    private bool _busy;

    [Inject] private IPdfApi Api { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private Navigation.CoworkeePages Links { get; set; } = null!;

    [Inject] private NavigationManager Navigation { get; set; } = null!;

    [Inject] private Ai.AssistantSurface Surface { get; set; } = null!;

    private IDisposable? _assistant;

    // the assistant's open_create fills the New template dialog ("show me how")
    protected override void OnInitialized() =>
        _assistant = Surface.Register(Ai.AssistantCreate.For<TemplateForm>("pdf-templates", L["Document templates"], form => InvokeAsync(() => CreateAsync(form))));

    public void Dispose() => _assistant?.Dispose();

    protected override async Task OnInitializedAsync()
    {
        await LoadAsync();
        await Snackbar.RunAsync(async () => _status = await Api.GetStatusAsync());
        await Snackbar.RunAsync(async () => _sets = await Api.GetDocumentSetsAsync());
    }

    private IReadOnlyList<DocumentSetDto> _sets = [];

    private string SetName(string set) => set == DocumentSets.Any
        ? L["Every data set"]
        : L[_sets.FirstOrDefault(s => string.Equals(s.EntitySet, set, StringComparison.OrdinalIgnoreCase))?.Title ?? Contracts.Data.EnumLabels.Humanize(set)];

    private Task LoadAsync() => Snackbar.RunAsync(async () => _templates = await Api.GetTemplatesAsync());

    private async Task ChangedAsync(RealtimeEnvelope envelope)
    {
        await LoadAsync();
        StateHasChanged();
    }

    private string Edit(string key) => Links.Href($"/admin/pdf/templates/{Uri.EscapeDataString(key)}") ?? string.Empty;

    internal static string State(PdfTemplateSummaryDto template) => !template.IsCode ? "custom" : template.IsOverridden ? "customized" : "default";

    private static Color StateColor(PdfTemplateSummaryDto template) => !template.IsCode ? Color.Primary : template.IsOverridden ? Color.Secondary : Color.Default;

    // a new list starts as a copy of the default list, a document with a small skeleton
    private Task CreateAsync() => CreateAsync(new TemplateForm());

    private async Task CreateAsync(TemplateForm form)
    {
        if (await Dialogs.ShowEditAsync(L["New document template"], form, async f =>
            {
                var request = f.Kind == PdfTemplateKind.List
                    ? Copy(await Api.GetTemplateAsync(ListTemplate), f.DisplayName)
                    : new SavePdfTemplateRequest(f.DisplayName, PdfTemplateKind.Document, Skeleton, Footer: PageFooter, Page: PdfPageSettings.Default, SampleData: SkeletonData);
                await Api.SaveTemplateAsync(f.Key.Trim(), request);
            }, Meta))
        {
            Navigation.NavigateTo(Edit(form.Key.Trim()));
        }
    }

    private async Task DuplicateAsync(PdfTemplateSummaryDto template)
    {
        var form = new TemplateForm { Key = CopyKey(template.Key), DisplayName = L["{0} (copy)", L[template.DisplayName]], Kind = template.Kind };
        if (await Dialogs.ShowEditAsync(L["Duplicate"], form, async f => await Api.SaveTemplateAsync(f.Key.Trim(), Copy(await Api.GetTemplateAsync(template.Key), f.DisplayName)),
                meta => Meta(meta, kind: false)))
        {
            Navigation.NavigateTo(Edit(form.Key.Trim()));
        }
    }

    private async Task DeleteAsync(PdfTemplateSummaryDto template)
    {
        var (title, message, action, icon) = template.IsCode
            ? (L["Reset to default"], L["Reset {0}? Your changes are lost.", L[template.DisplayName]], L["Reset"], Icons.Material.Outlined.SettingsBackupRestore)
            : (L["Delete"], L["Delete {0}? This cannot be undone.", L[template.DisplayName]], L["Delete"], Icons.Material.Outlined.DeleteForever);
        if (!await Dialogs.ConfirmAsync(title, message, action, L["Cancel"], icon))
        {
            return;
        }

        _busy = true;
        try
        {
            await Snackbar.RunAsync(() => Api.DeleteTemplateAsync(template.Key));
            await LoadAsync();
        }
        finally
        {
            _busy = false;
        }
    }

    private string CopyKey(string key)
    {
        var candidate = $"{key}.copy";
        for (var n = 2; _templates.Any(t => t.Key == candidate); n++)
        {
            candidate = $"{key}.copy{n}";
        }

        return candidate;
    }

    private static SavePdfTemplateRequest Copy(PdfTemplateDto source, string displayName) =>
        new(displayName, source.Kind, source.Body, source.Header, source.Footer, source.Page, source.SampleData, source.EntitySet);

    private void Meta(ObjectEditMeta<TemplateForm> meta) => Meta(meta, kind: true);

    private void Meta(ObjectEditMeta<TemplateForm> meta, bool kind)
    {
        meta.Property(f => f.Key).WithLabel(L["Key"]).WithDescription(L["Letters, digits, dots, hyphens and underscores, e.g. Sales.Invoice. Code and exports use it."]);
        meta.Property(f => f.DisplayName).WithLabel(L["Name"]);
        var kindProperty = meta.Property(f => f.Kind).WithLabel(L["Kind"]).WithDescription(L["A list renders the rows of an export, a document one record of a data set or a model of its own."]);
        if (!kind)
        {
            kindProperty.Ignore();
        }
    }

    private const string PageFooter = "<div style=\"text-align:right\"><span class=\"pageNumber\"></span> / <span class=\"totalPages\"></span></div>";

    private const string SkeletonData = "{\n  \"title\": \"Delivery note\",\n  \"number\": \"DN-1001\",\n  \"items\": [\n    { \"name\": \"Espresso machine\", \"quantity\": 1 },\n    { \"name\": \"Milk frother\", \"quantity\": 2 }\n  ]\n}";

    private const string Skeleton = """
        <!DOCTYPE html>
        <html>
        <head>
        <meta charset="utf-8">
        <style>
          body { font-family: -apple-system, "Segoe UI", Roboto, Helvetica, Arial, sans-serif; font-size: 10pt; color: #1f2937; }
          h1 { font-size: 18pt; color: #111827; margin: 0 0 4px; }
          .muted { color: #6b7280; }
          table { width: 100%; border-collapse: collapse; margin-top: 16px; }
          th { text-align: left; border-bottom: 2px solid #2563eb; padding: 6px; }
          td { border-bottom: 1px solid #e5e7eb; padding: 6px; }
        </style>
        </head>
        <body>
          <h1>{{ title }}</h1>
          <div class="muted">{{ number }}</div>
          <table>
            <thead><tr><th>Item</th><th>Quantity</th></tr></thead>
            <tbody>
            {{~ for item in items ~}}
              <tr><td>{{ item.name }}</td><td>{{ item.quantity }}</td></tr>
            {{~ end ~}}
            </tbody>
          </table>
        </body>
        </html>
        """;

    private sealed class TemplateForm
    {
        [Required, MaxLength(SavePdfTemplateRequest.KeyLength), RegularExpression(SavePdfTemplateRequest.KeyPattern)]
        public string Key { get; set; } = string.Empty;

        [Required, MaxLength(SavePdfTemplateRequest.DisplayNameLength)]
        public string DisplayName { get; set; } = string.Empty;

        public PdfTemplateKind Kind { get; set; } = PdfTemplateKind.Document;
    }
}
