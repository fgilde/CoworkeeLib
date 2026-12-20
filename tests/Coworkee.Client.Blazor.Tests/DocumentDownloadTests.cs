using Bunit;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Components.Documents;
using Coworkee.Client.Blazor.Data;
using Coworkee.Client.Blazor.Pdf;
using Coworkee.Contracts.Data;
using Coworkee.Contracts.Pdf;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

public sealed class DocumentDownloadTests : ClientTestBase
{
    private static readonly DocumentOptionsDto Options = new(
        [new PdfTemplateOptionDto("Gadgets.Label", "Label"), new PdfTemplateOptionDto("Data.Record", "Record sheet")],
        [ExportFileFormat.Pdf, ExportFileFormat.Docx, ExportFileFormat.Html], 200);

    private readonly IPdfApi _pdf = Substitute.For<IPdfApi>();
    private static readonly Guid Drill = Guid.CreateVersion7();

    private readonly FakeODataClient _odata = new FakeODataClient()
        .With("Gadgets", new Gadget(Drill, "Drill", "Tools"), new Gadget(Guid.CreateVersion7(), "Lamp", "Light"))
        .With("Crates", new Gadget(Guid.CreateVersion7(), "Drill", "Tools"));
    private readonly IRenderedComponent<MudPopoverProvider> _popovers;

    public DocumentDownloadTests()
    {
        Services.AddSingleton(_pdf);
        Services.AddScoped<PdfExports>();
        Services.AddSingleton<IODataClient>(_odata);
        AddAuthorization().SetAuthorized("Ada");
        _pdf.GetDocumentOptionsAsync(default!, default).ReturnsForAnyArgs(Options);
        _pdf.DownloadDocumentAsync(default!, default!, default, default, default).ReturnsForAnyArgs(new DocumentFile("Gadgets-1.docx", "application/x", [1]));
        _pdf.DownloadDocumentsAsync(default!, default!, default).ReturnsForAnyArgs(new DocumentFile("Gadgets.pdf", "application/pdf", [1]));
        Render<MudSnackbarProvider>();
        _popovers = Render<MudPopoverProvider>();
    }

    [Fact]
    public async Task Rows_download_a_document_in_the_chosen_template_and_format_and_the_selection_downloads_one_merged_pdf()
    {
        var module = JSInterop.SetupModule("./_content/Coworkee.Client.Blazor/coworkee.js");
        module.SetupVoid("download", _ => true).SetVoidResult();
        var table = Render<CoworkeeDataTable<Gadget>>(p => p.Add(t => t.EntitySet, "Gadgets").Add(t => t.MultiSelection, true).Add(t => t.Columns, Columns()));
        table.WaitForAssertion(() => table.FindAll("[data-testid='document-download-button']").Count.ShouldBe(2));
        table.FindAll("[data-testid='document-download-selected']").ShouldBeEmpty();

        await table.FindAll("[data-testid='document-download-button']")[0].ClickAsync(new());
        _popovers.WaitForAssertion(() => _popovers.FindAll(".mud-menu-item").Select(i => i.TextContent.Trim()).ShouldBe(["PDF", "Word", "HTML", "PDF", "Word", "HTML"]));
        await _popovers.InvokeAsync(() => _popovers.Find("[data-testid='document-Gadgets.Label-docx']").ClickAsync(new()));
        await _pdf.Received(1).DownloadDocumentAsync("Gadgets", Drill.ToString(), "Gadgets.Label", ExportFileFormat.Docx, Arg.Any<CancellationToken>());
        module.VerifyInvoke("download").Arguments[0].ShouldBe("Gadgets-1.docx");

        var grid = table.FindComponent<MudDataGrid<Gadget>>().Instance;
        await table.InvokeAsync(() => grid.SelectedItemsChanged.InvokeAsync([.. grid.FilteredItems]));
        table.WaitForAssertion(() => table.Find("[data-testid='document-download-selected'] button").TextContent.ShouldContain("Download 2 as…"));
        await table.Find("[data-testid='document-download-selected'] button").ClickAsync(new());
        _popovers.WaitForElement("[data-testid='document-Data.Record-merged']");
        await _popovers.InvokeAsync(() => _popovers.Find("[data-testid='document-Data.Record-merged']").ClickAsync(new()));

        await _pdf.Received(1).DownloadDocumentsAsync("Gadgets",
            Arg.Is<DocumentsRequest>(r => r.Keys.Count == 2 && r.Template == "Data.Record" && r.Format == ExportFileFormat.Pdf && r.Merge), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void A_table_or_a_set_without_documents_offers_none()
    {
        var off = Render<CoworkeeDataTable<Gadget>>(p => p.Add(t => t.EntitySet, "Gadgets").Add(t => t.Documents, false).Add(t => t.Columns, Columns()));
        off.WaitForAssertion(() => off.Markup.ShouldContain("Drill"));
        off.FindAll("[data-testid='document-download-button']").ShouldBeEmpty();

        _pdf.GetDocumentOptionsAsync("Crates", Arg.Any<CancellationToken>()).Returns(Task.FromException<DocumentOptionsDto>(new Api.ApiException(404, "NotFound", null)));
        var none = Render<CoworkeeDataTable<Gadget>>(p => p.Add(t => t.EntitySet, "Crates").Add(t => t.Columns, Columns()));
        none.WaitForAssertion(() => none.Markup.ShouldContain("Drill"));
        none.FindAll("[data-testid='document-download-button']").ShouldBeEmpty();
        _pdf.ReceivedCalls().Count(c => c.GetMethodInfo().Name == nameof(IPdfApi.GetDocumentOptionsAsync)).ShouldBe(1);
    }

    [Fact]
    public void An_app_without_the_pdf_module_is_asked_once_and_never_for_documents()
    {
        _pdf.GetStatusAsync(Arg.Any<CancellationToken>()).Returns(Task.FromException<PdfStatusDto>(new Api.ApiException(404, "NotFound", null)));
        foreach (var set in new[] { "Gadgets", "Crates", "Gadgets" })
        {
            var table = Render<CoworkeeDataTable<Gadget>>(p => p.Add(t => t.EntitySet, set).Add(t => t.Columns, Columns()));
            table.WaitForAssertion(() => table.Markup.ShouldContain("Drill"));
            table.FindAll("[data-testid='document-download-button']").ShouldBeEmpty();
        }

        _pdf.ReceivedCalls().Count(c => c.GetMethodInfo().Name == nameof(IPdfApi.GetStatusAsync)).ShouldBe(1);
        _pdf.ReceivedCalls().ShouldNotContain(c => c.GetMethodInfo().Name == nameof(IPdfApi.GetDocumentOptionsAsync));
    }

    [Fact]
    public async Task The_button_appears_when_a_template_is_added_and_downloads_the_record()
    {
        _pdf.GetDocumentOptionsAsync(default!, default).ReturnsForAnyArgs(new DocumentOptionsDto([], [ExportFileFormat.Pdf], 200));
        var module = JSInterop.SetupModule("./_content/Coworkee.Client.Blazor/coworkee.js");
        module.SetupVoid("download", _ => true).SetVoidResult();
        var button = Render<DocumentDownloadButton>(p => p.Add(b => b.EntitySet, "Shipments").Add(b => b.Key, "42"));
        button.Markup.Trim().ShouldBeEmpty();

        _pdf.GetDocumentOptionsAsync(default!, default).ReturnsForAnyArgs(Options with { Templates = [Options.Templates[0]] });
        await button.InvokeAsync(() => Services.GetRequiredService<FakeRealtimeConnection>().Push(PdfTopics.Changed));
        button.WaitForAssertion(() => button.Find("[data-testid='document-download-button']").TextContent.ShouldContain("Download as…"));

        await button.Find("[data-testid='document-download-button']").ClickAsync(new());
        _popovers.WaitForAssertion(() => _popovers.FindAll("[data-testid^='document-template-']").ShouldBeEmpty());
        // right-aligned below the button, opening to the left: at the right edge of a page head it stays on screen
        var popover = _popovers.Find(".mud-popover-open").ClassName!;
        popover.ShouldContain("mud-popover-top-right");
        popover.ShouldContain("mud-popover-anchor-bottom-right");
        await _popovers.InvokeAsync(() => _popovers.Find("[data-testid='document-Gadgets.Label-html']").ClickAsync(new()));

        await _pdf.Received(1).DownloadDocumentAsync("Shipments", "42", "Gadgets.Label", ExportFileFormat.Html, Arg.Any<CancellationToken>());
        module.VerifyInvoke("download");
    }

    [Fact]
    public async Task More_selected_records_than_the_server_allows_are_refused_before_asking()
    {
        _pdf.GetDocumentOptionsAsync(default!, default).ReturnsForAnyArgs(Options with { MaxBulk = 1 });
        var button = Render<DocumentDownloadButton>(p => p.Add(b => b.EntitySet, "Shipments").Add(b => b.Keys, ["1", "2"]));

        await button.WaitForElement("[data-testid='document-download-button']").ClickAsync(new());
        _popovers.WaitForElement("[data-testid='document-Data.Record-pdf']");
        await _popovers.InvokeAsync(() => _popovers.Find("[data-testid='document-Data.Record-pdf']").ClickAsync(new()));

        await _pdf.DidNotReceiveWithAnyArgs().DownloadDocumentsAsync(default!, default!, default);
    }

    private static RenderFragment Columns() => builder =>
    {
        builder.OpenComponent<PropertyColumn<Gadget, string>>(0);
        builder.AddComponentParameter(1, nameof(PropertyColumn<Gadget, string>.Property), (System.Linq.Expressions.Expression<Func<Gadget, string>>)(g => g.Name));
        builder.CloseComponent();
    };

    public sealed record Gadget(Guid Id, string Name, string Category);
}
