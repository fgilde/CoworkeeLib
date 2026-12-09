using Coworkee.Contracts.Pdf;
using Coworkee.Core.Security;
using Coworkee.OData.Transfer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Coworkee.Pdf.Tests;

/// <summary>The renderer against the real Gotenberg, the default list template and the export writer.</summary>
public sealed class PdfRenderingTests(PdfApp app)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private IPdfRenderer Renderer(string? url) =>
        new GotenbergPdfRenderer(new HttpClient(), Options.Create(new PdfOptions { GotenbergUrl = url }));

    [Fact]
    public async Task Gotenberg_renders_html_with_assets_header_footer_and_the_page_settings()
    {
        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
        var document = new PdfDocument("<h1>Größe ÄÖÜ</h1><img src=\"logo.png\" width=\"40\"><div style=\"page-break-before:always\">2</div>")
        {
            Header = "Acme", Footer = "<span class=\"pageNumber\"></span>/<span class=\"totalPages\"></span>",
            Page = new PdfPageSettings(PdfPaperSize.A5, Landscape: false, MarginTop: 25), Assets = [new PdfAsset("logo.png", png)],
        };

        var file = await Renderer(app.GotenbergUrl).RenderAsync(document, Ct);

        file.ShouldBePdf();
        PdfFiles.Pages(file).ShouldBe(2);
        var (width, height) = PdfFiles.Size(file);
        // A5 portrait: 148 x 210 mm
        width.ShouldBe(148 / 25.4 * 72, 2);
        height.ShouldBe(210 / 25.4 * 72, 2);
    }

    [Fact]
    public async Task Without_an_address_nothing_is_rendered_and_an_unreachable_gotenberg_says_so()
    {
        Renderer(null).Available.ShouldBeFalse();
        await Should.ThrowAsync<PdfRenderException>(() => Renderer(null).RenderAsync(new PdfDocument("<p/>"), Ct));
        var unreachable = await Should.ThrowAsync<PdfRenderException>(() => Renderer("http://127.0.0.1:9").RenderAsync(new PdfDocument("<p/>"), Ct));
        unreachable.Message.ShouldContain("127.0.0.1:9");
    }

    [Fact]
    public void Paper_and_margins_go_to_gotenberg_in_millimetres_and_snippets_get_the_side_margins()
    {
        var fields = GotenbergPdfRenderer.Fields(new PdfPageSettings(PdfPaperSize.Letter, Landscape: true, MarginLeft: 12.5)).ToDictionary();

        (fields["paperWidth"], fields["paperHeight"], fields["marginLeft"], fields["landscape"]).ShouldBe(("215.9mm", "279.4mm", "12.5mm", "true"));
        GotenbergPdfRenderer.Margin("<b>x</b>", new PdfPageSettings(MarginLeft: 12.5)).ShouldContain("padding:0 15mm 0 12.5mm");
        // the body of a header or footer shrinks to its content: only a full-width box lets parts align right
        GotenbergPdfRenderer.Margin("<b>x</b>", PdfPageSettings.Default).ShouldContain("<div class=\"coworkee-band\"><b>x</b></div>");
        GotenbergPdfRenderer.Margin("<b>x</b>", PdfPageSettings.Default).ShouldContain(".coworkee-band{width:100%");
        GotenbergPdfRenderer.Margin("<html><body>x</body></html>", PdfPageSettings.Default).ShouldBe("<html><body>x</body></html>");
    }

    [Fact]
    public async Task Templates_translate_their_texts_into_the_readers_language_with_t()
    {
        var content = new PdfTemplateContent("<p>{{ t \"Yes\" }} · {{ t \"Not a known <text>\" }}</p>");
        var previous = System.Globalization.CultureInfo.CurrentUICulture;
        System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo("de-DE");
        try
        {
            var document = await app.InScopeAsync(new ImpersonatedUser(null, Guid.CreateVersion7()),
                async services => await services.GetRequiredService<IPdfTemplateService>().RenderHtmlAsync(content, new { }, Ct));
            document.Html.ShouldBe("<p>Ja · Not a known &lt;text&gt;</p>");
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = previous;
        }
    }

    [Fact]
    public async Task The_default_list_template_escapes_the_cells_and_lists_more_rows_than_scribans_default_loop_limit()
    {
        var rows = Enumerable.Range(1, 1200).Select(i => new ListRow([$"Row {i}", i == 7 ? "<script>alert(1)</script>" : "ok"])).ToList();
        var model = new ListModel("Parcels", ["Name", "Note"], rows, 1500, "2026-12-08 10:00 UTC");

        var (document, file) = await app.InScopeAsync(new ImpersonatedUser(null, Guid.CreateVersion7()), async services =>
        {
            var templates = services.GetRequiredService<IPdfTemplateService>();
            var list = (await templates.ResolveAsync(CorePdfTemplates.List, Ct))!;
            return (await templates.RenderHtmlAsync(list.Content, model, Ct), await templates.RenderContentAsync(list.Content, model, Ct));
        });

        document.Html.Split("<tr>").Length.ShouldBe(1202);
        document.Html.ShouldContain("&lt;script&gt;alert(1)&lt;/script&gt;");
        document.Html.ShouldNotContain("<script>");
        document.Html.ShouldContain("1–1200 / 1500");
        document.Footer.ShouldContain("Parcels");
        document.Page.Landscape.ShouldBeTrue();
        file.ShouldBePdf();
        PdfFiles.Pages(file).ShouldBeGreaterThan(10);
    }

    [Fact]
    public async Task The_export_writer_caps_the_rows_and_refuses_unknown_and_document_templates()
    {
        var templates = Substitute.For<IPdfTemplateService>();
        var list = new PdfTemplateDefinition("Data.List", "List", PdfTemplateKind.List, new PdfTemplateContent("x"), new object());
        templates.ResolveAsync("Data.List", Arg.Any<CancellationToken>()).Returns(list);
        templates.ResolveAsync(InvoiceTemplates.Key, Arg.Any<CancellationToken>()).Returns(list with { Kind = PdfTemplateKind.Document });
        object? rendered = null;
        templates.RenderContentAsync(list.Content, Arg.Do<object>(m => rendered = m), Contracts.Data.ExportFileFormat.Pdf, Arg.Any<CancellationToken>()).Returns([1]);
        var writer = new PdfExportWriter(templates, Substitute.For<IPdfRenderer>(), Options.Create(new PdfOptions { MaxListRows = 2 }), TimeProvider.System);
        var table = new ExportTable("Parcels", ["Name"], [["a"], ["b"], ["c"]], 3);

        (await writer.WriteAsync(table, null, Ct)).ShouldBe([1]);
        writer.Supports(Contracts.Data.ExportFileFormat.Docx).ShouldBeTrue();
        writer.Supports(Contracts.Data.ExportFileFormat.Pdf).ShouldBeFalse();
        writer.Supports(Contracts.Data.ExportFileFormat.Csv).ShouldBeFalse();

        var model = rendered.ShouldBeOfType<ListModel>();
        (model.Title, model.Shown, model.Total, model.Truncated).ShouldBe(("Parcels", 2, 3, true));
        await Should.ThrowAsync<Microsoft.OData.ODataException>(() => writer.WriteAsync(table, "Nope", Ct));
        await Should.ThrowAsync<Microsoft.OData.ODataException>(() => writer.WriteAsync(table, InvoiceTemplates.Key, Ct));
    }

    [Fact]
    public async Task A_long_pdf_list_renders_in_parts_merged_into_one_file_while_word_stays_one_document()
    {
        var templates = Substitute.For<IPdfTemplateService>();
        var renderer = Substitute.For<IPdfRenderer>();
        var list = new PdfTemplateDefinition("Data.List", "List", PdfTemplateKind.List, new PdfTemplateContent("x"), new object());
        templates.ResolveAsync("Data.List", Arg.Any<CancellationToken>()).Returns(list);
        var models = new List<ListModel>();
        templates.RenderContentAsync(list.Content, Arg.Do<object>(m => models.Add((ListModel)m)), Arg.Any<Contracts.Data.ExportFileFormat>(), Arg.Any<CancellationToken>())
            .Returns(_ => [(byte)models.Count]);
        IReadOnlyList<byte[]>? merged = null;
        renderer.MergeAsync(Arg.Do<IReadOnlyList<byte[]>>(f => merged = f), Arg.Any<CancellationToken>()).Returns([9]);
        var writer = new PdfExportWriter(templates, renderer, Options.Create(new PdfOptions { MaxListRows = 5, ListRowsPerPart = 2 }), TimeProvider.System);
        var table = new ExportTable("Parcels", ["Name"], [.. Enumerable.Range(1, 6).Select(i => (IReadOnlyList<string?>)[$"p{i}"])], 6);

        (await writer.WriteAsync(table, null, Contracts.Data.ExportFileFormat.Pdf, Ct)).ShouldBe([9]);

        merged!.Select(f => f[0]).ShouldBe([(byte)1, (byte)2, (byte)3]);
        models.Select(m => (m.Rows.Count, m.Part!.First, m.Part.Last)).ShouldBe([(2, 1, 2), (2, 3, 4), (1, 5, 5)]);
        models.ShouldAllBe(m => m.Shown == 5 && m.Total == 6 && m.Truncated && m.Part!.Count == 3);

        models.Clear();
        await writer.WriteAsync(table, null, Contracts.Data.ExportFileFormat.Docx, Ct);
        models.Single().Part.ShouldBeNull();
        models.Single().Rows.Count.ShouldBe(5);
    }
}
