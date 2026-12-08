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
        _pdf.PreviewAsync(default!, default).ReturnsForAnyArgs(Pdf);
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

    [Fact]
    public async Task Without_a_renderer_both_pages_say_so_and_the_editor_asks_for_no_preview()
    {
        _pdf.GetStatusAsync(default).ReturnsForAnyArgs(new PdfStatusDto(false, []));

        var list = Render<PdfTemplates>();
        list.WaitForAssertion(() => list.Find("[data-testid='pdf-unavailable']"));
        var editor = Render<PdfTemplateDetail>(p => p.Add(d => d.Key, "Sales.Invoice"));
        editor.WaitForAssertion(() => editor.Find("[data-testid='pdf-unavailable']"));
        editor.Find("[data-testid='pdf-preview-refresh']").HasAttribute("disabled").ShouldBeTrue();

        await _pdf.DidNotReceiveWithAnyArgs().PreviewAsync(default!, default);
    }

    [Fact]
    public async Task The_editor_previews_marks_changes_renders_again_after_a_pause_and_saves()
    {
        var editor = Render<PdfTemplateDetail>(p => p.Add(d => d.Key, "Sales.Invoice"));

        editor.WaitForAssertion(() => editor.Find("[data-testid='pdf-preview']"));
        editor.Find("[data-testid='pdf-template-state']").TextContent.Trim().ShouldBe("customized");
        editor.FindAll("[data-testid='unsaved']").ShouldBeEmpty();
        editor.Find("[data-testid='reset-pdf-template']").HasAttribute("disabled").ShouldBeFalse();
        await _pdf.Received(1).PreviewAsync(Arg.Is<SavePdfTemplateRequest>(r => r.SampleData!.Contains("R-1")), Arg.Any<CancellationToken>());

        await editor.InvokeAsync(() => editor.Find("input[data-testid='pdf-template-name']").Change("Invoice 2"));
        editor.WaitForAssertion(() => editor.Find("[data-testid='unsaved']"));
        editor.WaitForAssertion(() => _pdf.Received(2).PreviewAsync(Arg.Any<SavePdfTemplateRequest>(), Arg.Any<CancellationToken>()));
        await _pdf.Received(1).PreviewAsync(Arg.Is<SavePdfTemplateRequest>(r => r.DisplayName == "Invoice 2"), Arg.Any<CancellationToken>());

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
        _pdf.PreviewAsync(default!, default).ThrowsAsyncForAnyArgs(new ApiException(400, "Validation", new Dictionary<string, string[]> { ["Body"] = ["Body (1,4): unexpected end"] }));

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
        await _dialogs.Find("[data-testid='export-schedule-save']").ClickAsync(new());

        (await showing)!.Query.ShouldBe("?$filter=Category eq 'Tools'&format=pdf&template=Sales.Orders");
        ExportScheduleDialog.WithFormat("?format=pdf&template=Sales.Orders", ExportFileFormat.Csv).ShouldBe("?format=csv");
        ExportScheduleDialog.WithFormat("?format=csv", ExportFileFormat.Pdf, "My list").ShouldBe("?format=pdf&template=My%20list");
    }
}
