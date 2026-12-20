using System.Text;
using System.Text.Json;
using Coworkee.Application.Ai;
using Coworkee.Contracts.Extraction;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.Extraction.Tests;

/// <summary>The AI step with a fake model: the structured request, parts of long documents and their merge, failed parts, the file, automatic schemas.</summary>
public sealed class ExtractorTests
{
    private readonly FakeStructuredAi _ai = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly DocumentContent Pdf = new("invoice.pdf", "application/pdf", Encoding.ASCII.GetBytes("%PDF-1.4"));

    private DocumentDataExtractor Extractor(int pagesPerChunk = 1) =>
        new(new ServiceCollection().AddSingleton<IAiStructuredGenerator>(_ai).BuildServiceProvider(), Options.Create(new DocumentExtractionOptions { PagesPerChunk = pagesPerChunk }));

    private static object Part(object values, object[]? evidence = null, bool continues = false) => new { values, evidence = evidence ?? [], continuesPrevious = continues };

    [Fact]
    public async Task One_request_with_the_schema_as_response_format_the_text_the_file_and_the_hints()
    {
        _ai.Answer(Part(new { number = "RE-42", date = "2026-11-30", total = 119.0, kind = "Invoice", lines = new[] { new { text = "Freight", amount = 100.0 } } },
            [new { field = "number", confidence = 0.97, page = 1, quote = "Invoice RE-42" }, new { field = "lines[0].amount", confidence = 0.8, page = 1, quote = "100,00" }]));

        var result = await Extractor(pagesPerChunk: 8).ExtractAsync(Pdf, new DocumentText(["Invoice RE-42", "Total 119,00"], "tika"), ExtractionSchema.For<Invoice>("invoice"), null, Ct);

        result.IsSuccess.ShouldBeTrue(result.Error?.Message);
        var request = _ai.Requests.ShouldHaveSingleItem();
        request.Schema.GetProperty("properties").GetProperty("values").GetProperty("properties").GetProperty("number").ShouldNotBe(default);
        request.Schema.GetProperty("required").EnumerateArray().Select(e => e.GetString()).ShouldBe(["values", "evidence", "continuesPrevious"]);
        request.Input.ShouldContain("--- Page 2 ---\nTotal 119,00");
        request.Instructions.ShouldContain("Also called: Inv. no.");
        request.Instructions.ShouldContain("Allowed values: Invoice, CreditNote");
        request.Files.ShouldHaveSingleItem().Name.ShouldBe("invoice.pdf"); // short enough for one request: the PDF goes along
        var extraction = result.Value;
        (extraction.Status, extraction.SchemaKey, extraction.Engine, extraction.Model, extraction.FileName).ShouldBe((ExtractionStatus.Done, "invoice", "tika", "fake-model", "invoice.pdf"));
        extraction.ValuesAs<Invoice>()!.ShouldSatisfyAllConditions(
            i => i.Number.ShouldBe("RE-42"), i => i.Date.ShouldBe(new DateOnly(2026, 11, 30)), i => i.Total.ShouldBe(119m), i => i.Lines.Single().Amount.ShouldBe(100m));
        extraction.EvidenceOf("number").ShouldBe(new ExtractionEvidence("number", 0.97, 1, "Invoice RE-42"));
        extraction.EvidenceOf("lines[0].amount")!.Confidence.ShouldBe(0.8);
        extraction.Text.ShouldBe("Invoice RE-42\fTotal 119,00");
        extraction.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public async Task Parts_are_merged_into_one_record_with_an_item_split_across_pages_joined()
    {
        // page 1: the number unsure and the first line; page 2: the number sure, the first line's amount and a second line; page 3 fails
        _ai.Answer(Part(new { number = "RE-4Z", date = (string?)null, total = (double?)null, kind = (string?)null, lines = new object[] { new { text = "Freight Hamburg", amount = (double?)null } } },
                [new { field = "number", confidence = 0.4, page = 1, quote = "RE-4Z" }, new { field = "lines[0].text", confidence = 0.9, page = 1, quote = "Freight Hamburg" }]))
            .Answer(Part(new { number = "RE-42", date = "2026-11-30", total = (double?)null, kind = (string?)null, lines = new object[] { new { text = "Freight Hamburg", amount = 100.0 }, new { text = "Customs", amount = 19.0 } } },
                [new { field = "number", confidence = 0.95, page = 2, quote = "Invoice RE-42" }, new { field = "lines[1].amount", confidence = 0.7, page = 2, quote = "19,00" }], continues: true))
            .Fail("The AI provider could not answer: timeout");

        var result = await Extractor().ExtractAsync(Pdf, new DocumentText(["page one", "page two", "page three"], "tika"), ExtractionSchema.For<Invoice>("invoice"), null, Ct);

        result.IsSuccess.ShouldBeTrue(result.Error?.Message);
        _ai.Requests.Count.ShouldBe(3);
        _ai.Requests.ToArray()[1].Input.ShouldContain("The previous pages ended with these entries: {\"lines\":{\"text\":\"Freight Hamburg\",\"amount\":null}}");
        _ai.Requests.ShouldAllBe(r => r.Files == null); // three parts: only the text
        var invoice = result.Value.ValuesAs<Invoice>()!;
        invoice.Number.ShouldBe("RE-42"); // the surer part wins
        invoice.Date.ShouldBe(new DateOnly(2026, 11, 30));
        invoice.Lines.Select(l => (l.Text, l.Amount)).ShouldBe([("Freight Hamburg", 100m), ("Customs", 19m)]);
        result.Value.EvidenceOf("number")!.Page.ShouldBe(2);
        result.Value.EvidenceOf("lines[0].text")!.Page.ShouldBe(1);
        result.Value.EvidenceOf("lines[1].amount")!.Quote.ShouldBe("19,00"); // index of the second part's entry moved behind the joined one
        result.Value.Warnings.ShouldBe(["Pages 3 could not be extracted: The AI provider could not answer: timeout"]);
    }

    [Fact]
    public async Task Entries_that_do_not_continue_stay_apart_and_a_missing_required_value_warns()
    {
        _ai.Answer(Part(new { number = (string?)null, lines = new object[] { new { text = "A", amount = 1.0 } } }))
            .Answer(Part(new { number = (string?)null, lines = new object[] { new { text = "B", amount = 1.0 } } }, continues: true));

        var result = await Extractor().ExtractAsync(Pdf, new DocumentText(["1", "2"], "tika"), ExtractionSchema.For<Invoice>("invoice"), null, Ct);

        result.Value.ValuesAs<Invoice>()!.Lines.Select(l => l.Text).ShouldBe(["A", "B"]); // their texts differ: two items
        result.Value.Warnings.ShouldBe(["Invoice number was not found in the document."]);
        result.Value.Values!.Value.GetProperty("total").ValueKind.ShouldBe(JsonValueKind.Null); // every field is there
    }

    [Fact]
    public async Task Every_part_failing_fails_the_extraction_with_the_reason()
    {
        _ai.Fail("quota exceeded");

        var result = await Extractor().ExtractAsync(Pdf, new DocumentText(["only page"], "tika"), ExtractionSchema.For<Invoice>("invoice"), null, Ct);

        result.IsSuccess.ShouldBeFalse();
        result.Error!.Message.ShouldBe("The document could not be extracted: quota exceeded");
    }

    [Fact]
    public async Task Without_text_the_file_goes_alone_and_a_model_that_cannot_read_it_is_refused()
    {
        _ai.Answer(Part(new { number = "RE-42" }));
        var scanned = await Extractor().ExtractAsync(Pdf, DocumentText.None(), ExtractionSchema.For<Invoice>("invoice"), null, Ct);
        scanned.IsSuccess.ShouldBeTrue();
        var request = _ai.Requests.ShouldHaveSingleItem();
        request.Files.ShouldHaveSingleItem();
        request.Input.ShouldContain("read the attached file");
        scanned.Value.Engine.ShouldBe("none");

        _ai.ReadsFiles = false;
        var refused = await Extractor().ExtractAsync(Pdf, DocumentText.None("The text extraction server did not answer in time."), ExtractionSchema.For<Invoice>("invoice"), null, Ct);
        refused.Error!.Message.ShouldContain("need the text extraction server");

        _ai.ReadsFiles = true;
        (await Extractor().ExtractAsync(Pdf, DocumentText.None(), ExtractionSchema.For<Invoice>(), new ExtractionOptions { File = ExtractionFileMode.Never }, Ct)).IsSuccess.ShouldBeFalse();
    }

    [Fact]
    public async Task An_automatic_schema_proposes_the_fields_first_and_extracts_them()
    {
        _ai.Answer(new
            {
                title = "Bill of lading",
                fields = new object[]
                {
                    new { name = "bl number", label = "B/L no.", type = "Text", description = "top right", fields = (object[]?)null },
                    new { name = "containers", label = "Containers", type = "Items", description = (string?)null, fields = new object[] { new { name = "number", label = "Container", type = "Text", description = (string?)null } } },
                },
            })
            .Answer(Part(new { blnumber = "HLCU123", containers = new[] { new { number = "MSCU1234565" } } }));

        var result = await Extractor().ExtractAsync(Pdf, new DocumentText(["B/L HLCU123"], "tika"), ExtractionSchema.Auto("shipping papers"), null, Ct);

        result.IsSuccess.ShouldBeTrue(result.Error?.Message);
        _ai.Requests.First().Instructions.ShouldContain("shipping papers");
        var schema = result.Value.Schema;
        (schema.Title, schema.IsAuto, result.Value.SchemaKey).ShouldBe(("Bill of lading", false, "auto"));
        schema.Fields.Select(f => (f.Name, f.Type)).ShouldBe([("blnumber", ExtractionFieldType.Text), ("containers", ExtractionFieldType.Items)]);
        result.Value.Values!.Value.GetProperty("containers")[0].GetProperty("number").GetString().ShouldBe("MSCU1234565");
    }

    [Fact]
    public async Task Without_an_ai_model_nothing_is_asked()
    {
        _ai.Available = false;

        var result = await Extractor().ExtractAsync(Pdf, new DocumentText(["x"], "text"), ExtractionSchema.For<Invoice>(), null, Ct);

        result.Error!.Code.ShouldBe("extraction.ai_unavailable");
        _ai.Requests.ShouldBeEmpty();
    }

    /// <summary>Opens the pictures it was given; any other id is not found.</summary>
    private sealed class Pictures(Dictionary<string, DocumentContent> pictures) : IDocumentSourceResolver
    {
        public Task<Coworkee.Core.Results.Result<DocumentContent>> OpenAsync(string id, CancellationToken cancellationToken) =>
            Task.FromResult<Coworkee.Core.Results.Result<DocumentContent>>(pictures.TryGetValue(id, out var picture) ? picture : Coworkee.Core.Results.Error.NotFound("x", "not found"));
    }

    private static byte[] WhitePng(int width, int height)
    {
        using var bitmap = new SkiaSharp.SKBitmap(width, height);
        bitmap.Erase(SkiaSharp.SKColors.White);
        using var data = SkiaSharp.SKImage.FromBitmap(bitmap).Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    [Fact]
    public async Task Reference_pictures_go_before_the_document_with_their_labels_and_the_region_drawn()
    {
        var pictures = new Dictionary<string, DocumentContent>
        {
            ["a"] = new("old-invoice.png", "image/png", WhitePng(200, 100)),
            ["b"] = new("notes.txt", "text/plain", "x"u8.ToArray()),
        };
        var services = new ServiceCollection().AddSingleton<IAiStructuredGenerator>(_ai).AddKeyedSingleton<IDocumentSourceResolver>("pictures", new Pictures(pictures)).BuildServiceProvider();
        var extractor = new DocumentDataExtractor(services, Options.Create(new DocumentExtractionOptions()));
        var schema = new ExtractionSchema
        {
            Key = "invoice",
            Fields =
            [
                new ExtractionField
                {
                    Name = "number", Label = "Invoice no.",
                    References = [new("pictures", "a", new ExtractionRegion(0.5, 0.1, 0.25, 0.2), "right of 'Invoice'"), new("pictures", "b"), new("pictures", "gone"), new("nowhere", "a")],
                },
                new ExtractionField { Name = "kind", Label = "Kind", AllowedValues = ["Invoice", "Credit note"], OpenValues = true },
            ],
        };
        _ai.Answer(Part(new { number = "RE-1", kind = "Rechnung" }));

        var result = await extractor.ExtractAsync(Pdf, new DocumentText(["Invoice RE-1"], "tika"), schema, null, Ct);

        result.IsSuccess.ShouldBeTrue(result.Error?.Message);
        var request = _ai.Requests.ShouldHaveSingleItem();
        request.Files!.Select(f => f.Name).ShouldBe(["old-invoice.png", "invoice.pdf"]); // the text file, the missing one and the unknown kind are left out
        var reference = request.Files![0];
        reference.Label.ShouldStartWith(ExtractionReferences.Preamble);
        reference.Label.ShouldContain("Example for the field \"Invoice no.\" (number). Hint: right of 'Invoice'.");
        reference.Label.ShouldContain("x=50%, y=10%, width=25%, height=20%");
        reference.Label.ShouldContain("Do NOT take the values from the example.");
        request.Files![1].Label.ShouldBe(ExtractionReferences.DocumentLabel);
        using (var marked = SkiaSharp.SKBitmap.Decode(reference.Content.ToArray()))
        {
            marked.GetPixel(100, 10).ShouldBe(SkiaSharp.SKColors.Red); // the top left corner of the frame
            marked.GetPixel(5, 5).ShouldBe(SkiaSharp.SKColors.White);
        }

        // known values: listed, not enforced
        request.Instructions.ShouldContain("Known values: Invoice, Credit note");
        request.Schema.GetProperty("properties").GetProperty("values").GetProperty("properties").GetProperty("kind").TryGetProperty("enum", out _).ShouldBeFalse();
        result.Value.Values!.Value.GetProperty("kind").GetString().ShouldBe("Rechnung");
    }

    [Fact]
    public async Task Without_pictures_the_model_gets_no_reference_and_a_schema_checks_its_references()
    {
        _ai.ReadsFiles = false;
        var services = new ServiceCollection().AddSingleton<IAiStructuredGenerator>(_ai)
            .AddKeyedSingleton<IDocumentSourceResolver>("pictures", new Pictures(new() { ["a"] = new("a.png", "image/png", WhitePng(10, 10)) })).BuildServiceProvider();
        var field = new ExtractionField { Name = "number", Label = "No.", References = [new("pictures", "a")] };
        _ai.Answer(Part(new { number = "1" }));

        (await new DocumentDataExtractor(services, Options.Create(new DocumentExtractionOptions())).ExtractAsync(
            Pdf, new DocumentText(["1"], "tika"), new ExtractionSchema { Fields = [field] }, null, Ct)).IsSuccess.ShouldBeTrue();

        _ai.Requests.ShouldHaveSingleItem().Files.ShouldBeNull();
        new ExtractionSchema { Fields = [field with { References = [new("p", "a", new ExtractionRegion(0.9, 0, 0.2, 0.1))] }] }.Problem().ShouldNotBeNull();
        new ExtractionSchema { Fields = [field with { References = [.. Enumerable.Repeat(new ExtractionReference("p", "a"), 4)] }] }.Problem().ShouldNotBeNull();
        new ExtractionSchema { Fields = [field] }.Problem().ShouldBeNull();
    }
}
