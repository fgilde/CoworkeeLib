using Bunit;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Exports;
using Coworkee.Client.Blazor.Pages.Admin;
using Coworkee.Client.Blazor.Pdf;
using Coworkee.Contracts.Data;
using Coworkee.Contracts.Mailing;
using Coworkee.Contracts.Pdf;
using Coworkee.Contracts.Reporting;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Coworkee.Client.Blazor.Tests;

public sealed class PdfTemplatesTests : ClientTestBase
{
    private static readonly byte[] Pdf = "%PDF-1.7 test"u8.ToArray();

    private readonly IPdfApi _pdf = Substitute.For<IPdfApi>();
    private readonly IRenderedComponent<MudDialogProvider> _dialogs;

    public PdfTemplatesTests()
    {
        Services.AddSingleton(_pdf);
        Services.AddScoped<PdfExports>();
        _pdf.GetStatusAsync(default).ReturnsForAnyArgs(new PdfStatusDto(true, [new PdfTemplateOptionDto("Data.List", "List")]));
        _pdf.GetTemplatesAsync(default).ReturnsForAnyArgs([
            new PdfTemplateSummaryDto("Data.List", "List", PdfTemplateKind.List, true, false, null),
            new PdfTemplateSummaryDto("Sales.Invoice", "Invoice", PdfTemplateKind.Document, true, true, DateTimeOffset.UtcNow),
            new PdfTemplateSummaryDto("Ops.Note", "Delivery note", PdfTemplateKind.Document, false, false, DateTimeOffset.UtcNow)]);
        _pdf.GetTemplateAsync(default!, default).ReturnsForAnyArgs(call => Template(call.Arg<string>()));
        _pdf.PreviewAsync(default!, default, default, default, default).ReturnsForAnyArgs(Pdf);
        Render<MudPopoverProvider>();
        Render<MudSnackbarProvider>();
        _dialogs = Render<MudDialogProvider>();
    }

    private static PdfTemplateDto Template(string key, string name = "Invoice") => new(key, name, PdfTemplateKind.Document, "<h1>{{ number }}</h1>", null,
        "<span class=\"pageNumber\"></span>", PdfPageSettings.Default, "{\n  \"number\": \"R-1\"\n}", key != "Ops.Note", key == "Sales.Invoice",
        [new MailVariableDto("number", "string", "R-1", false)]);

    private async Task ConfirmAsync(string button) =>
        await _dialogs.InvokeAsync(() => _dialogs.WaitForElements("button").First(b => b.TextContent.Trim() == button).ClickAsync(new()));

    [Fact]
    public async Task The_list_shows_code_changed_and_own_templates_resets_and_deletes_and_follows_other_sessions()
    {
        var page = Render<PdfTemplates>();

        page.WaitForAssertion(() => page.Find("[data-testid='pdf-template-state-Data.List']").TextContent.Trim().ShouldBe("default"));
        page.Find("[data-testid='pdf-template-state-Sales.Invoice']").TextContent.Trim().ShouldBe("customized");
        page.Find("[data-testid='pdf-template-state-Ops.Note']").TextContent.Trim().ShouldBe("custom");
        page.FindAll("[data-testid='reset-pdf-template-Data.List'], [data-testid='delete-pdf-template-Data.List']").ShouldBeEmpty();
        page.FindAll("[data-testid='pdf-unavailable']").ShouldBeEmpty();
        page.Find("[data-testid='pdf-template-Ops.Note'] a").GetAttribute("href").ShouldEndWith("/admin/pdf/templates/Ops.Note");

        var resetting = page.InvokeAsync(() => page.Find("[data-testid='reset-pdf-template-Sales.Invoice']").ClickAsync(new()));
        await ConfirmAsync("Reset");
        await resetting;
        await _pdf.Received(1).DeleteTemplateAsync("Sales.Invoice", Arg.Any<CancellationToken>());

        var deleting = page.InvokeAsync(() => page.Find("[data-testid='delete-pdf-template-Ops.Note']").ClickAsync(new()));
        await ConfirmAsync("Delete");
        await deleting;
        await _pdf.Received(1).DeleteTemplateAsync("Ops.Note", Arg.Any<CancellationToken>());

        _pdf.GetTemplatesAsync(default).ReturnsForAnyArgs([new PdfTemplateSummaryDto("Data.List", "List", PdfTemplateKind.List, true, true, DateTimeOffset.UtcNow)]);
        await page.InvokeAsync(() => Services.GetRequiredService<FakeRealtimeConnection>().Push(PdfTemplates.Topic));
        page.WaitForAssertion(() => page.Find("[data-testid='pdf-template-state-Data.List']").TextContent.Trim().ShouldBe("customized"));
        page.FindAll("[data-testid^='pdf-template-state-']").Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_new_list_template_starts_as_a_copy_of_the_default_list_and_opens()
    {
        _pdf.GetTemplateAsync("Data.List", Arg.Any<CancellationToken>()).Returns(Template("Data.List", "List") with { Kind = PdfTemplateKind.List, Body = "<table></table>" });
        var page = Render<PdfTemplates>();

        var creating = page.InvokeAsync(() => page.WaitForElement("[data-testid='new-pdf-template']").ClickAsync(new()));
        _dialogs.WaitForElement("form");
        await _dialogs.InvokeAsync(() => InputByLabel(_dialogs.Find("form"), "Key").Change("Sales.Orders"));
        await _dialogs.InvokeAsync(() => InputByLabel(_dialogs.Find("form"), "Name").Change("Orders"));
        await _dialogs.InvokeAsync(() => _dialogs.FindComponent<MudSelect<PdfTemplateKind>>().Instance.ValueChanged.InvokeAsync(PdfTemplateKind.List));
        await _dialogs.InvokeAsync(() => _dialogs.Find("form").SubmitAsync());
        await creating;

        await _pdf.Received(1).SaveTemplateAsync("Sales.Orders",
            Arg.Is<SavePdfTemplateRequest>(r => r.DisplayName == "Orders" && r.Kind == PdfTemplateKind.List && r.Body == "<table></table>"), Arg.Any<CancellationToken>());
        Services.GetRequiredService<NavigationManager>().Uri.ShouldEndWith("/admin/pdf/templates/Sales.Orders");
    }

    // "show me how": the assistant opens the page's own create dialog prefilled; the user saves, nothing is written before
    [Fact]
    public async Task Open_create_fills_the_new_template_dialog_of_the_page()
    {
        var page = Render<PdfTemplates>();
        page.WaitForAssertion(() => page.Find("[data-testid='pdf-template-Ops.Note']"));
        var openCreate = Services.GetServices<Ai.IAssistantClientAction>().Single(a => a.Name == "open_create");

        var result = await openCreate.RunAsync(System.Text.Json.JsonDocument.Parse("""{"values":{"key":"Ops.Receipt","displayName":"Receipt","Kind":"list","Body":"<x>"}}""").RootElement,
            Xunit.TestContext.Current.CancellationToken);

        result.Succeeded.ShouldBeTrue();
        System.Text.Json.JsonSerializer.Serialize(result.Answer, Contracts.CoworkeeJson.Web).ShouldBe("""{"status":"opened"}""");
        _dialogs.WaitForAssertion(() => InputByLabel(_dialogs.Find("form"), "Key").GetAttribute("value").ShouldBe("Ops.Receipt"));
        InputByLabel(_dialogs.Find("form"), "Name").GetAttribute("value").ShouldBe("Receipt");
        _dialogs.FindComponent<MudSelect<PdfTemplateKind>>().Instance.Value.ShouldBe(PdfTemplateKind.List);
        await _pdf.DidNotReceiveWithAnyArgs().SaveTemplateAsync(default!, default!, default);
    }

    // the assistant can point at a template in the list and at the open template
    [Fact]
    public void Rows_and_the_detail_header_carry_guide_anchors()
    {
        var list = Render<PdfTemplates>();
        list.WaitForAssertion(() => list.Find("[data-guide-table='pdf-templates'] tr.cw-guide-row-Ops-Note"));

        var detail = Render<PdfTemplateDetail>(p => p.Add(d => d.Key, "Ops.Note"));
        detail.WaitForAssertion(() => detail.Find("[data-guide='record:pdf-templates:Ops.Note']"));
    }

    [Fact]
    public async Task Without_a_renderer_both_pages_say_so_and_the_editor_previews_html()
    {
        _pdf.GetStatusAsync(default).ReturnsForAnyArgs(new PdfStatusDto(false, []));
        _pdf.PreviewAsync(default!, default, default, default, default).ReturnsForAnyArgs("<html><body><h1>R-1</h1></body></html>"u8.ToArray());

        var list = Render<PdfTemplates>();
        list.WaitForAssertion(() => list.Find("[data-testid='pdf-unavailable']"));
        var editor = Render<PdfTemplateDetail>(p => p.Add(d => d.Key, "Sales.Invoice"));
        editor.WaitForAssertion(() => editor.Find("[data-testid='pdf-preview']"));
        editor.Find("[data-testid='pdf-unavailable']");
        editor.Find("[data-testid='pdf-preview-refresh']").HasAttribute("disabled").ShouldBeFalse();
        // the preview is narrow: the PDF viewer gets no thumbnail column
        editor.FindComponent<MudBlazor.Extensions.Components.MudExFileDisplay>().Instance.ParametersForSubControls
            .ShouldContainKeyAndValue(nameof(MudBlazor.Extensions.Components.MudExFileDisplayPdf.HideThumbnails), true);

        await _pdf.Received(1).PreviewAsync(Arg.Any<SavePdfTemplateRequest>(), null, null, ExportFileFormat.Html, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_document_template_binds_to_a_set_takes_its_fields_and_previews_a_record_found_by_search()
    {
        _pdf.GetDocumentSetsAsync(default).ReturnsForAnyArgs([new DocumentSetDto("Parcels", "Parcels"), new DocumentSetDto("Shipments", "Shipments")]);
        _pdf.GetDocumentSampleAsync("Parcels", Arg.Any<CancellationToken>()).Returns(new DocumentSampleDto("""{ "record": { "name": "Box" } }""",
            [new MailVariableDto("record.name", "string", "Box", false)]));
        _pdf.SearchRecordsAsync("Parcels", Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns([new DocumentRecordDto("7", "Blue box")]);
        _pdf.GetTemplateAsync("Ops.Note", Arg.Any<CancellationToken>()).Returns(Template("Ops.Note", "Delivery note") with { SampleData = null });
        var editor = Render<PdfTemplateDetail>(p => p.Add(d => d.Key, "Ops.Note"));
        editor.WaitForAssertion(() => editor.Find("[data-testid='pdf-preview']"));
        editor.FindAll("[data-testid='pdf-preview-record']").ShouldBeEmpty();

        await editor.InvokeAsync(() => editor.FindComponents<MudSelect<string>>().Single().Instance.ValueChanged.InvokeAsync("Parcels"));
        editor.WaitForAssertion(() => editor.Find("[data-testid='pdf-preview-record']"));
        await _pdf.Received(1).GetDocumentSampleAsync("Parcels", Arg.Any<CancellationToken>());

        var picker = editor.FindComponent<MudAutocomplete<DocumentRecordDto>>().Instance;
        (await picker.SearchFunc!("blue", CancellationToken.None)).Single().Text.ShouldBe("Blue box");
        await editor.InvokeAsync(() => picker.ValueChanged.InvokeAsync(new DocumentRecordDto("7", "Blue box")));
        // at least once: on a slow machine the debounced preview of the set change may also run after the pick
        await _pdf.Received().PreviewAsync(Arg.Is<SavePdfTemplateRequest>(r => r.EntitySet == "Parcels"), "Parcels", "7", ExportFileFormat.Pdf, Arg.Any<CancellationToken>());

        await editor.InvokeAsync(() => editor.Find("[data-testid='save-pdf-template']").ClickAsync(new()));
        await _pdf.Received(1).SaveTemplateAsync("Ops.Note",
            Arg.Is<SavePdfTemplateRequest>(r => r.EntitySet == "Parcels" && r.SampleData!.Contains("Box")), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Sets_show_their_titles_in_the_list_and_both_selects_of_the_editor()
    {
        _pdf.GetDocumentSetsAsync(default).ReturnsForAnyArgs([new DocumentSetDto("CmsPages", "CMS pages"), new DocumentSetDto("DocumentTypes", "Document types")]);
        _pdf.GetTemplatesAsync(default).ReturnsForAnyArgs([
            new PdfTemplateSummaryDto("Cms.Sheet", "Page sheet", PdfTemplateKind.Document, false, false, null, "CmsPages"),
            new PdfTemplateSummaryDto("Data.Record", "Record sheet", PdfTemplateKind.Document, true, false, null, DocumentSets.Any)]);
        var list = Render<PdfTemplates>();
        list.WaitForAssertion(() => list.Find("[data-testid='pdf-template-set-Cms.Sheet']").TextContent.Trim().ShouldBe("CMS pages"));
        list.Find("[data-testid='pdf-template-set-Data.Record']").TextContent.Trim().ShouldBe("Every data set");

        _pdf.GetTemplateAsync("Ops.Note", Arg.Any<CancellationToken>()).Returns(Template("Ops.Note", "Delivery note") with { EntitySet = "DocumentTypes" });
        var editor = Render<PdfTemplateDetail>(p => p.Add(d => d.Key, "Ops.Note"));
        editor.WaitForAssertion(() => editor.Find("[data-testid='pdf-preview']"));
        var bound = editor.FindComponents<MudSelect<string>>().First().Instance;
        bound.Value.ShouldBe("DocumentTypes");
        bound.ToStringFunc!("DocumentTypes").ShouldBe("Document types");
        bound.ToStringFunc("CmsPages").ShouldBe("CMS pages");
        _pdf.GetTemplateAsync("Data.Record", Arg.Any<CancellationToken>()).Returns(Template("Data.Record", "Record sheet") with { EntitySet = DocumentSets.Any });
        var sheet = Render<PdfTemplateDetail>(p => p.Add(d => d.Key, "Data.Record"));
        sheet.WaitForAssertion(() => sheet.Find("[data-testid='pdf-preview-set']"));
        var preview = sheet.FindComponents<MudSelect<string>>().Single(s => s.Instance.Clearable).Instance;
        preview.ToStringFunc!("CmsPages").ShouldBe("CMS pages");
        preview.ToStringFunc(null).ShouldBeNull();
    }

    [Fact]
    public void A_code_template_shows_its_set_without_letting_it_change()
    {
        _pdf.GetDocumentSetsAsync(default).ReturnsForAnyArgs([new DocumentSetDto("Parcels", "Parcels")]);
        _pdf.GetTemplateAsync("Sales.Invoice", Arg.Any<CancellationToken>()).Returns(Template("Sales.Invoice") with { EntitySet = DocumentSets.Any });
        var editor = Render<PdfTemplateDetail>(p => p.Add(d => d.Key, "Sales.Invoice"));

        editor.WaitForAssertion(() => editor.Find("[data-testid='pdf-preview-set']"));
        var set = editor.FindComponents<MudSelect<string>>().First().Instance;
        set.Value.ShouldBe(DocumentSets.Any);
        set.Disabled.ShouldBeTrue();
        editor.FindComponent<MudAutocomplete<DocumentRecordDto>>().Instance.Disabled.ShouldBeTrue();
    }

    [Fact]
    public void The_editor_has_a_back_button_to_the_template_list()
    {
        var editor = Render<PdfTemplateDetail>(p => p.Add(d => d.Key, "Sales.Invoice"));

        var back = editor.WaitForElement("[data-testid='back']");
        back.GetAttribute("href").ShouldEndWith("/admin/pdf/templates");
        back.TextContent.ShouldContain("Document templates");
    }

    [Fact]
    public async Task The_editor_previews_marks_changes_renders_again_after_a_pause_and_saves()
    {
        var editor = Render<PdfTemplateDetail>(p => p.Add(d => d.Key, "Sales.Invoice"));

        editor.WaitForAssertion(() => editor.Find("[data-testid='pdf-preview']"));
        editor.Find("[data-testid='pdf-template-state']").TextContent.Trim().ShouldBe("customized");
        editor.FindAll("[data-testid='unsaved']").ShouldBeEmpty();
        editor.Find("[data-testid='reset-pdf-template']").HasAttribute("disabled").ShouldBeFalse();
        await _pdf.Received(1).PreviewAsync(Arg.Is<SavePdfTemplateRequest>(r => r.SampleData!.Contains("R-1")), null, null, ExportFileFormat.Pdf, Arg.Any<CancellationToken>());

        await editor.InvokeAsync(() => editor.Find("input[data-testid='pdf-template-name']").Change("Invoice 2"));
        editor.WaitForAssertion(() => editor.Find("[data-testid='unsaved']"));
        editor.WaitForAssertion(() => _pdf.Received(2).PreviewAsync(Arg.Any<SavePdfTemplateRequest>(), Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<ExportFileFormat>(), Arg.Any<CancellationToken>()));
        await _pdf.Received(1).PreviewAsync(Arg.Is<SavePdfTemplateRequest>(r => r.DisplayName == "Invoice 2"), null, null, ExportFileFormat.Pdf, Arg.Any<CancellationToken>());

        _pdf.GetTemplateAsync("Sales.Invoice", Arg.Any<CancellationToken>()).Returns(Template("Sales.Invoice", "Invoice 2"));
        await editor.InvokeAsync(() => editor.Find("[data-testid='save-pdf-template']").ClickAsync(new()));

        await _pdf.Received(1).SaveTemplateAsync("Sales.Invoice",
            Arg.Is<SavePdfTemplateRequest>(r => r.DisplayName == "Invoice 2" && r.Body == "<h1>{{ number }}</h1>" && r.Header == null && r.Page == PdfPageSettings.Default),
            Arg.Any<CancellationToken>());
        editor.WaitForAssertion(() => editor.FindAll("[data-testid='unsaved']").ShouldBeEmpty());
    }

    [Fact]
    public async Task Template_errors_of_the_preview_show_under_the_editor()
    {
        _pdf.PreviewAsync(default!, default, default, default, default).ThrowsAsyncForAnyArgs(new ApiException(400, "Validation", new Dictionary<string, string[]> { ["Body"] = ["Body (1,4): unexpected end"] }));

        var editor = Render<PdfTemplateDetail>(p => p.Add(d => d.Key, "Sales.Invoice"));

        editor.WaitForAssertion(() => editor.Find("[data-testid='pdf-template-errors']").TextContent.ShouldContain("Body (1,4): unexpected end"));
        editor.Find("[data-testid='pdf-preview-error']").TextContent.ShouldContain("The preview could not be rendered.");
    }

    [Fact]
    public async Task Another_session_saving_reloads_a_clean_editor_and_keeps_a_changed_one()
    {
        var editor = Render<PdfTemplateDetail>(p => p.Add(d => d.Key, "Sales.Invoice"));
        editor.WaitForAssertion(() => editor.Find("[data-testid='pdf-preview']"));
        var realtime = Services.GetRequiredService<FakeRealtimeConnection>();

        _pdf.GetTemplateAsync("Sales.Invoice", Arg.Any<CancellationToken>()).Returns(Template("Sales.Invoice", "Invoice (elsewhere)"));
        await editor.InvokeAsync(() => realtime.Push(PdfTemplates.Topic));
        editor.WaitForAssertion(() => editor.Find("input[data-testid='pdf-template-name']").GetAttribute("value").ShouldBe("Invoice (elsewhere)"));

        await editor.InvokeAsync(() => editor.Find("input[data-testid='pdf-template-name']").Change("Mine"));
        _pdf.GetTemplateAsync("Sales.Invoice", Arg.Any<CancellationToken>()).Returns(Template("Sales.Invoice", "Theirs"));
        await editor.InvokeAsync(() => realtime.Push(PdfTemplates.Topic));
        editor.Find("input[data-testid='pdf-template-name']").GetAttribute("value").ShouldBe("Mine");
        editor.Find("[data-testid='unsaved']");
    }

    [Fact]
    public async Task Pdf_choices_are_cached_until_a_template_changes_and_missing_module_means_none()
    {
        var exports = Services.GetRequiredService<PdfExports>();
        var changed = 0;
        exports.Changed += () => changed++;

        (await exports.GetAsync()).Available.ShouldBeTrue();
        (await exports.GetAsync()).ListTemplates.Single().Key.ShouldBe("Data.List");
        await _pdf.Received(1).GetStatusAsync(Arg.Any<CancellationToken>());

        _pdf.GetStatusAsync(default).ReturnsForAnyArgs(new PdfStatusDto(true, [new("Data.List", "List"), new("Sales.Orders", "Orders")]));
        Services.GetRequiredService<FakeRealtimeConnection>().Push(PdfTopics.Changed);
        changed.ShouldBe(1);
        (await exports.GetAsync()).ListTemplates.Count.ShouldBe(2);

        _pdf.GetStatusAsync(default).ThrowsAsyncForAnyArgs(new ApiException(404, "NotFound", null));
        Services.GetRequiredService<FakeRealtimeConnection>().Push(PdfTopics.Changed);
        (await exports.GetAsync()).Available.ShouldBeFalse();
    }

    [Fact]
    public async Task The_schedule_dialog_offers_pdf_with_a_template_choice_and_keeps_it_in_the_query()
    {
        _pdf.GetStatusAsync(default).ReturnsForAnyArgs(new PdfStatusDto(true, [new("Data.List", "List"), new("Sales.Orders", "Orders")]));
        var schedule = new ExportScheduleDto(Guid.CreateVersion7(), "Gadgets", "Weekly", "?$filter=Category eq 'Tools'&format=pdf&template=Sales.Orders",
            new ReportSchedule(SubscriptionFrequency.Weekly, new TimeOnly(7, 0), "UTC", DayOfWeek.Monday), null, [], DateTimeOffset.UtcNow.AddDays(1), null, null);

        var showing = _dialogs.InvokeAsync(() => ExportScheduleDialog.ShowAsync(Services.GetRequiredService<IDialogService>(), "Schedule export", "Gadgets", schedule.Query, null, schedule));
        _dialogs.WaitForAssertion(() => _dialogs.Find("[data-testid='export-schedule-template']"));
        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-testid='export-schedule-save']").ClickAsync(new()));

        (await showing)!.Query.ShouldBe("?$filter=Category eq 'Tools'&format=pdf&template=Sales.Orders");
        ExportScheduleDialog.WithFormat("?format=pdf&template=Sales.Orders", ExportFileFormat.Csv).ShouldBe("?format=csv");
        ExportScheduleDialog.WithFormat("?format=csv", ExportFileFormat.Pdf, "My list").ShouldBe("?format=pdf&template=My%20list");
    }
}
