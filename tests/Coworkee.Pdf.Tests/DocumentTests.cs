using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using Coworkee.Contracts.Data;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Pdf;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

namespace Coworkee.Pdf.Tests;

/// <summary>Documents of records: templates bound to a set, the record as the export reads it, the formats, bulk downloads and the editor's set binding.</summary>
public sealed class DocumentTests(PdfApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    private async Task<HttpClient> ViewerAsync() => app.As(await app.CreateUserAsync(_setup.TenantId, Parcel.View), _setup.TenantId);

    private static async Task<string> Text(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        return Encoding.UTF8.GetString(await response.Content.ReadAsByteArrayAsync(Ct));
    }

    [Fact]
    public async Task The_record_sheet_shows_the_fields_the_user_may_read_and_nothing_hidden()
    {
        var id = await app.AddParcelAsync(_setup.TenantId, "Box <A>");
        var viewer = await ViewerAsync();

        var response = await viewer.GetAsync($"/api/v1/documents/Parcels/{id}?template={CorePdfTemplates.Record}&format=html", Ct);

        response.Content.Headers.ContentType!.MediaType.ShouldBe("text/html");
        // the record sheet is for every set: named after the set and the record's name
        response.Content.Headers.ContentDisposition!.FileNameStar.ShouldBe("Parcels - Box A.html");
        var html = await Text(response);
        html.ShouldContain("<h1>Box &lt;A&gt;</h1>");
        html.ShouldContain("<th>Weight</th>");
        html.ShouldMatch(@"<td>12[.,]5</td>");
        html.ShouldContain("<th>Created at</th>");
        html.ShouldMatch(@"<td>[^<]+ UTC</td>");
        html.ShouldContain("<th>Fragile</th><td>Yes</td>");
        html.ShouldNotContain("Secret");
        html.ShouldNotContain("s3cret");
        html.ShouldNotContain("internal-note");

        // in the language chosen in the app (Accept-Language): German numbers and dates, the request culture stays English
        using var german = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/documents/Parcels/{id}?template={CorePdfTemplates.Record}&format=html");
        german.Headers.AcceptLanguage.ParseAdd("de-DE");
        var germanHtml = await Text(await viewer.SendAsync(german, Ct));
        germanHtml.ShouldContain("<td>12,5</td>");
        germanHtml.ShouldContain("<td>Ja</td>");
        germanHtml.ShouldMatch(@"<td>\d{2}\.\d{2}\.\d{4} \d{2}:\d{2} UTC</td>");

        // a holder of the protected field's permission sees it
        var secrets = app.As(await app.CreateUserAsync(_setup.TenantId, Parcel.View, Parcel.Secrets), _setup.TenantId);
        (await Text(await secrets.GetAsync($"/api/v1/documents/Parcels/{id}?template={CorePdfTemplates.Record}&format=html", Ct))).ShouldContain("s3cret");
    }

    [Fact]
    public async Task Row_filters_tenants_and_the_view_permission_guard_the_records()
    {
        var hidden = await app.AddParcelAsync(_setup.TenantId, "Hidden");
        var other = await app.CreateTenantAdminAsync();
        var theirs = await app.AddParcelAsync(other.TenantId, "Theirs");
        var mine = await app.AddParcelAsync(_setup.TenantId, "Mine");
        var viewer = await ViewerAsync();

        (await viewer.GetAsync($"/api/v1/documents/Parcels/{hidden}?format=html", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await viewer.GetAsync($"/api/v1/documents/Parcels/{theirs}?format=html", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await viewer.GetAsync("/api/v1/documents/Parcels/not-a-guid?format=html", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await viewer.GetAsync($"/api/v1/documents/Nope/{mine}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        var stranger = app.As(await app.CreateUserAsync(_setup.TenantId), _setup.TenantId);
        (await stranger.GetAsync($"/api/v1/documents/Parcels/{mine}?format=html", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await stranger.GetAsync("/api/v1/documents/Parcels", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await stranger.PostAsJsonAsync("/api/v1/documents/Parcels", new DocumentsRequest([mine.ToString()], Format: ExportFileFormat.Html), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task The_menus_list_the_sets_own_templates_first_and_a_set_without_documents_none()
    {
        var viewer = await ViewerAsync();

        var options = await viewer.GetFromJsonAsync<DocumentOptionsDto>("/api/v1/documents/Parcels", Ct);

        options!.Templates.Select(t => t.Key).ShouldBe([ParcelTemplates.Key, CorePdfTemplates.Record]);
        options.Formats.ShouldBe([ExportFileFormat.Pdf, ExportFileFormat.Docx, ExportFileFormat.Html]);
        options.MaxBulk.ShouldBe(3);
        (await viewer.GetFromJsonAsync<DocumentOptionsDto>("/api/v1/documents/Crates", Ct))!.Templates.ShouldBeEmpty();
        (await viewer.GetAsync($"/api/v1/documents/Crates/{Guid.NewGuid()}?format=html", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        // the invoice renders a model of its own: no record template
        var id = await app.AddParcelAsync(_setup.TenantId, "Box");
        (await viewer.GetAsync($"/api/v1/documents/Parcels/{id}?template={InvoiceTemplates.Key}&format=html", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await viewer.GetAsync($"/api/v1/documents/Parcels/{id}?format=xlsx", Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        // without a template: the set's own first
        (await Text(await viewer.GetAsync($"/api/v1/documents/Parcels/{id}?format=html", Ct))).ShouldContain("<h1>Box</h1><p>12");
    }

    [Fact]
    public async Task Word_documents_open_contain_the_text_and_number_their_pages()
    {
        var id = await app.AddParcelAsync(_setup.TenantId, "Fragile box");
        var viewer = await ViewerAsync();

        var response = await viewer.GetAsync($"/api/v1/documents/Parcels/{id}?template={CorePdfTemplates.Record}&format=docx", Ct);

        response.EnsureSuccessStatusCode();
        response.Content.Headers.ContentType!.MediaType.ShouldBe(Coworkee.OData.Transfer.DataExport.DocxContentType);
        using var word = WordprocessingDocument.Open(new MemoryStream(await response.Content.ReadAsByteArrayAsync(Ct)), false);
        var body = word.MainDocumentPart!.Document!.Body!;
        body.InnerText.ShouldContain("Fragile box");
        body.InnerText.ShouldContain("Weight");
        body.InnerText.ShouldNotContain("s3cret");
        var footer = word.MainDocumentPart.FooterParts.ShouldHaveSingleItem().Footer!;
        footer.Descendants<SimpleField>().Select(f => f.Instruction!.Value!.Trim()).ShouldBe(["PAGE", "NUMPAGES"]);
        footer.InnerText.ShouldContain("Parcels");
        body.Elements<SectionProperties>().Single().GetFirstChild<PageMargin>()!.Left!.Value.ShouldBe((uint)Math.Round(18 * 1440 / 25.4));
    }

    [Fact]
    public async Task A_pdf_comes_from_gotenberg_and_several_records_come_zipped_or_merged()
    {
        var a = await app.AddParcelAsync(_setup.TenantId, "First");
        var b = await app.AddParcelAsync(_setup.TenantId, "Second");
        var hidden = await app.AddParcelAsync(_setup.TenantId, "Hidden");
        var viewer = await ViewerAsync();

        var single = await viewer.GetAsync($"/api/v1/documents/Parcels/{a}?template={CorePdfTemplates.Record}&format=pdf", Ct);
        (await single.Content.ReadAsByteArrayAsync(Ct)).ShouldBePdf();

        var zipped = await viewer.PostAsJsonAsync("/api/v1/documents/Parcels", new DocumentsRequest([a.ToString(), b.ToString(), hidden.ToString()], Format: ExportFileFormat.Html), Ct);
        zipped.EnsureSuccessStatusCode();
        zipped.Content.Headers.ContentType!.MediaType.ShouldBe("application/zip");
        zipped.Content.Headers.ContentDisposition!.FileNameStar.ShouldBe("Parcel label.zip");
        using (var zip = new ZipArchive(new MemoryStream(await zipped.Content.ReadAsByteArrayAsync(Ct))))
        {
            zip.Entries.Select(e => e.Name).ShouldBe(["Parcel label - First.html", "Parcel label - Second.html"]);
        }

        var merged = await viewer.PostAsJsonAsync("/api/v1/documents/Parcels",
            new DocumentsRequest([a.ToString(), b.ToString()], CorePdfTemplates.Record, ExportFileFormat.Pdf, Merge: true), Ct);
        merged.Content.Headers.ContentDisposition!.FileNameStar.ShouldBe("Parcels.pdf");
        var file = await merged.Content.ReadAsByteArrayAsync(Ct);
        file.ShouldBePdf();
        PdfFiles.Pages(file).ShouldBe(2);

        var tooMany = new DocumentsRequest([.. Enumerable.Range(0, 4).Select(_ => Guid.NewGuid().ToString())], Format: ExportFileFormat.Html);
        (await viewer.PostAsJsonAsync("/api/v1/documents/Parcels", tooMany, Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await viewer.PostAsJsonAsync("/api/v1/documents/Parcels", new DocumentsRequest([a.ToString()], Format: ExportFileFormat.Html, Merge: true), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Files_are_named_by_template_and_record_and_zip_entries_never_collide()
    {
        var a = await app.AddParcelAsync(_setup.TenantId, "Twin");
        var b = await app.AddParcelAsync(_setup.TenantId, "Twin");
        var slash = await app.AddParcelAsync(_setup.TenantId, "In/Out");
        var viewer = await ViewerAsync();

        (await viewer.GetAsync($"/api/v1/documents/Parcels/{a}?format=html", Ct)).Content.Headers.ContentDisposition!.FileNameStar.ShouldBe("Parcel label - Twin.html");
        (await viewer.GetAsync($"/api/v1/documents/Parcels/{slash}?template={CorePdfTemplates.Record}&format=docx", Ct)).Content.Headers.ContentDisposition!.FileNameStar
            .ShouldBe("Parcels - InOut.docx");

        var zipped = await viewer.PostAsJsonAsync("/api/v1/documents/Parcels", new DocumentsRequest([a.ToString(), b.ToString(), slash.ToString()], CorePdfTemplates.Record, ExportFileFormat.Html), Ct);
        using var zip = new ZipArchive(new MemoryStream(await zipped.Content.ReadAsByteArrayAsync(Ct)));
        zip.Entries.Select(e => e.Name).ShouldBe(["Parcels - Twin.html", "Parcels - Twin (2).html", "Parcels - InOut.html"]);
        zipped.Content.Headers.ContentDisposition!.FileNameStar.ShouldBe("Parcels.zip");
    }

    [Fact]
    public void File_names_drop_what_file_systems_refuse_and_stay_short()
    {
        DocumentHandlers.FileName("Parcels - In/Out\0. ", ExportFileFormat.Pdf).ShouldBe("Parcels - InOut.pdf");
        // Windows' refused characters on every server: the file usually lands on Windows
        DocumentHandlers.FileName("Invoice: 7 <a|b>?*\"x\\y", ExportFileFormat.Pdf).ShouldBe("Invoice 7 abxy.pdf");
        DocumentHandlers.FileName("  ", ExportFileFormat.Html).ShouldBe("document.html");
        DocumentHandlers.FileName(new string('x', 300), null).ShouldBe(new string('x', 150) + ".zip");
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        new[] { "A.pdf", "a.pdf", "A.pdf", "B.pdf" }.Select(n => DocumentHandlers.Unique(n, taken)).ShouldBe(["A.pdf", "a (2).pdf", "A (3).pdf", "B.pdf"]);
    }

    [Fact]
    public async Task Templates_get_values_for_people_and_the_stored_values_and_false_reads_no()
    {
        var id = await app.AddParcelAsync(_setup.TenantId, "Light box", fragile: false);
        var request = new SavePdfTemplateRequest("Raw", PdfTemplateKind.Document,
            "{{ record.fragile }}|{{ raw.fragile }}|{{ raw.weight > 12 }}|{{ for f in fields }}{{ if f.name == 'Weight' }}{{ f.label }}={{ f.raw }}{{ end }}{{ end }}|{{ set }}|{{ title }}",
            EntitySet: "Parcels");

        var preview = await Admin.PostAsJsonAsync($"/api/v1/pdf/templates/preview?record={id}&format=html", request, Ct);

        var html = Encoding.UTF8.GetString((await preview.Content.ReadFromJsonAsync<byte[]>(Ct))!);
        html.ShouldMatch(@"No\|false\|true\|Weight=12[.,]50*\|Parcels\|Light box");
        var sample = await Admin.GetFromJsonAsync<DocumentSampleDto>("/api/v1/pdf/sets/Parcels/sample", Ct);
        sample!.Variables.Select(v => v.Name).ShouldContain("raw.weight");
        sample.SampleData.ShouldContain("\"Yes\"");
    }

    [Fact]
    public async Task Administrators_bind_templates_to_sets_and_preview_them_with_a_real_record()
    {
        var id = await app.AddParcelAsync(_setup.TenantId, "Preview box");
        var request = new SavePdfTemplateRequest("Packing slip", PdfTemplateKind.Document, "<h1>{{ record.name }}</h1>", EntitySet: "parcels");

        (await Admin.PutAsJsonAsync("/api/v1/pdf/templates/Parcels.Slip", request, Ct)).EnsureSuccessStatusCode();
        (await Admin.PutAsJsonAsync("/api/v1/pdf/templates/Parcels.Bad", request with { EntitySet = "Crates" }, Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Admin.PutAsJsonAsync("/api/v1/pdf/templates/Parcels.Bad", request with { EntitySet = "Nope" }, Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var saved = await Admin.GetFromJsonAsync<PdfTemplateDto>("/api/v1/pdf/templates/Parcels.Slip", Ct);
        saved!.EntitySet.ShouldBe("Parcels");
        saved.Variables.Select(v => v.Name).ShouldContain("record.weight");
        saved.Variables.Select(v => v.Name).ShouldNotContain("record.internal_note");
        saved.SampleData.ShouldContain("\"Weight\"");
        (await Admin.GetFromJsonAsync<List<PdfTemplateSummaryDto>>("/api/v1/pdf/templates", Ct))!.Single(t => t.Key == "Parcels.Slip").EntitySet.ShouldBe("Parcels");
        var sets = (await Admin.GetFromJsonAsync<List<DocumentSetDto>>("/api/v1/pdf/sets", Ct))!;
        sets.ShouldContain(new DocumentSetDto("Parcels", "Parcels"));
        sets.Select(s => s.EntitySet).ShouldNotContain("Crates");
        (await Admin.GetFromJsonAsync<DocumentSampleDto>("/api/v1/pdf/sets/Parcels/sample", Ct))!.Variables.Select(v => v.Name).ShouldContain("record.fragile");
        var found = await Admin.GetFromJsonAsync<List<DocumentRecordDto>>("/api/v1/pdf/sets/Parcels/records?search=preview", Ct);
        // the first two text fields the administrator may read
        found!.ShouldHaveSingleItem().ShouldBe(new DocumentRecordDto(id.ToString(), "Preview box · s3cret"));

        var preview = await Admin.PostAsJsonAsync($"/api/v1/pdf/templates/preview?record={id}&format=html", request, Ct);
        Encoding.UTF8.GetString((await preview.Content.ReadFromJsonAsync<byte[]>(Ct))!).ShouldContain("<h1>Preview box</h1>");
        (await Admin.PostAsJsonAsync($"/api/v1/pdf/templates/preview?record={Guid.NewGuid()}&format=html", request, Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        // the code template keeps its set, an override changes the layout only
        (await Admin.PutAsJsonAsync($"/api/v1/pdf/templates/{ParcelTemplates.Key}", request with { DisplayName = "Label", EntitySet = null }, Ct)).EnsureSuccessStatusCode();
        (await Admin.GetFromJsonAsync<PdfTemplateDto>($"/api/v1/pdf/templates/{ParcelTemplates.Key}", Ct))!.EntitySet.ShouldBe("Parcels");

        var viewer = await ViewerAsync();
        (await viewer.GetFromJsonAsync<DocumentOptionsDto>("/api/v1/documents/Parcels", Ct))!.Templates.Select(t => t.DisplayName)
            .ShouldBe(["Label", "Packing slip", "Record sheet"]);
        (await viewer.GetAsync("/api/v1/pdf/sets/Parcels/sample", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task List_exports_render_word_and_html_from_the_list_template()
    {
        await app.AddParcelAsync(_setup.TenantId, "Listed");
        await app.AddParcelAsync(_setup.TenantId, "Hidden");
        var viewer = await ViewerAsync();

        var html = await viewer.GetAsync("/api/v1/data/Parcels/export?format=html&columns=Name,Weight,Fragile,CreatedAt&fileName=parcels", Ct);
        html.Content.Headers.ContentDisposition!.FileNameStar.ShouldBe("parcels.html");
        var text = await Text(html);
        text.ShouldContain("<td>Listed</td>");
        // titled by the set, not the file; columns by their labels; values for people
        text.ShouldContain("<h1>Parcels</h1>");
        text.ShouldContain("<th>Name</th><th>Weight</th><th>Fragile</th><th>Created at</th>");
        text.ShouldMatch(@"<td>Listed</td><td>12[.,]5</td><td>Yes</td><td>[^<]+ UTC</td>");
        text.ShouldNotContain("Hidden");

        var docx = await viewer.GetAsync("/api/v1/data/Parcels/export?format=docx&columns=Name", Ct);
        docx.EnsureSuccessStatusCode();
        using var word = WordprocessingDocument.Open(new MemoryStream(await docx.Content.ReadAsByteArrayAsync(Ct)), false);
        word.MainDocumentPart!.Document!.Body!.Descendants<Table>().ShouldHaveSingleItem().InnerText.ShouldContain("Listed");
        word.MainDocumentPart.Document.Body.Elements<SectionProperties>().Single().GetFirstChild<PageSize>()!.Orient!.Value.ShouldBe(PageOrientationValues.Landscape);
    }
}
