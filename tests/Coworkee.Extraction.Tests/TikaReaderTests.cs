using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SkiaSharp;

namespace Coworkee.Extraction.Tests;

/// <summary>The text reader against a real Apache Tika server with Tesseract: a PDF with a text layer, a scanned PDF page and a picture.</summary>
public sealed class TikaReaderTests : IAsyncLifetime
{
    public const string Image = "apache/tika:3.4.0.0-full";

    private readonly IContainer _tika = new ContainerBuilder(Image)
        .WithName($"extract-tika-test-{Guid.NewGuid():N}"[..32])
        .WithPortBinding(9998, true)
        .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(r => r.ForPort(9998).ForPath("/version")))
        .Build();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await _tika.StartAsync(Ct);

    public async ValueTask DisposeAsync() => await _tika.DisposeAsync();

    [Fact]
    public async Task A_pdf_is_read_per_page_with_its_text_layer_and_a_scanned_page_through_ocr()
    {
        var reader = Reader();
        reader.IsAvailable.ShouldBeTrue();
        reader.ReadsWithOcr.ShouldBeTrue();

        var text = await reader.ReadAsync(new DocumentContent("invoice.pdf", "application/pdf", Pdf()), Ct);

        (text.Engine, text.Problem, text.Pages.Count).ShouldBe(("tika", null, 2));
        text.Pages[0].ShouldContain("Invoice RE-2026-0042");
        text.Pages[0].ShouldContain("Total 119.00 EUR");
        text.Pages[1].ToUpperInvariant().ShouldContain("DELIVERY NOTE 4711"); // no text layer: Tesseract read it
    }

    [Fact]
    public async Task A_picture_is_read_through_ocr_and_without_ocr_it_has_no_text()
    {
        var picture = new DocumentContent("scan.png", "image/png", Png("PARCEL 8150 GRAZ"));

        var text = await Reader().ReadAsync(picture, Ct);
        (text.Engine, text.Problem).ShouldBe(("tika", null));
        text.Full.ToUpperInvariant().ShouldContain("PARCEL 8150 GRAZ");

        (await Reader(ocr: false).ReadAsync(picture, Ct)).IsEmpty.ShouldBeTrue();
    }

    [Fact]
    public async Task A_broken_file_gives_a_problem_and_no_server_gives_no_text()
    {
        var broken = await Reader().ReadAsync(new DocumentContent("broken.pdf", "application/pdf", "%PDF-1.7 nothing"u8.ToArray()), Ct);
        (broken.IsEmpty, broken.Problem).ShouldBe((true, "The text extraction server could not read the file (422)."));

        var none = Reader(server: false);
        none.IsAvailable.ShouldBeFalse();
        (await none.ReadAsync(new DocumentContent("a.pdf", "application/pdf", Pdf()), Ct)).IsEmpty.ShouldBeTrue();
        (await none.ReadAsync(new DocumentContent("a.csv", "text/csv", "a;b"u8.ToArray()), Ct)).ShouldSatisfyAllConditions(
            t => t.Engine.ShouldBe("text"), t => t.Full.ShouldBe("a;b"));
    }

    private DocumentTextReader Reader(bool ocr = true, bool server = true)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:tika"] = server ? $"http://{_tika.Hostname}:{_tika.GetMappedPublicPort(9998)}" : null,
        }).Build();
        var http = new ServiceCollection().AddHttpClient().BuildServiceProvider().GetRequiredService<IHttpClientFactory>();
        return new DocumentTextReader(configuration, http, Options.Create(new DocumentExtractionOptions { Ocr = ocr }), NullLogger<DocumentTextReader>.Instance);
    }

    /// <summary>Page one with a text layer, page two a picture of text only, as a scanner makes it.</summary>
    private static byte[] Pdf()
    {
        using var stream = new MemoryStream();
        using (var document = SKDocument.CreatePdf(stream))
        {
            using var font = new SKFont(SKTypeface.Default, 18);
            using var paint = new SKPaint { Color = SKColors.Black };
            var page = document.BeginPage(595, 842);
            page.DrawText("Invoice RE-2026-0042", 60, 100, font, paint);
            page.DrawText("Total 119.00 EUR", 60, 140, font, paint);
            document.EndPage();

            using var scan = SKBitmap.Decode(Png("DELIVERY NOTE 4711"));
            document.BeginPage(595, 842).DrawBitmap(scan, new SKRect(40, 80, 555, 80 + 515f * scan.Height / scan.Width));
            document.EndPage();
            document.Close();
        }

        return stream.ToArray();
    }

    private static byte[] Png(string text)
    {
        using var bitmap = new SKBitmap(1400, 260);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.White);
            using var font = new SKFont(SKTypeface.FromFamilyName("Arial", SKFontStyle.Bold) ?? SKTypeface.Default, 96);
            using var paint = new SKPaint { Color = SKColors.Black, IsAntialias = true };
            canvas.DrawText(text, 50, 170, font, paint);
        }

        using var image = SKImage.FromBitmap(bitmap);
        return image.Encode(SKEncodedImageFormat.Png, 100).ToArray();
    }
}
