using System.Text.RegularExpressions;
using Coworkee.Contracts.Pdf;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using HtmlToOpenXml;

namespace Coworkee.Pdf;

/// <summary>
/// The rendered HTML of a template as a Word document (HtmlToOpenXml, in process): the body, header and footer in the page's paper, orientation and
/// margins; <c>pageNumber</c> and <c>totalPages</c> elements become Word's page fields. Only images embedded as data URLs are taken, remote ones are skipped.
/// Word lays the content out itself: CSS of style blocks and flex or grid layouts do not carry over, inline styles, tables and lists do.
/// </summary>
internal static partial class WordDocuments
{
    private const string PageMarker = "⟦PAGE⟧";
    private const string PagesMarker = "⟦NUMPAGES⟧";

    public static async Task<byte[]> FromHtmlAsync(PdfDocument document, CancellationToken cancellationToken)
    {
        using var stream = new MemoryStream();
        using (var word = WordprocessingDocument.Create(stream, WordprocessingDocumentType.Document))
        {
            var main = word.AddMainDocumentPart();
            main.Document = new Document(new Body(Section(document.Page)));
            var converter = new HtmlConverter(main) { ImageProcessing = ImageProcessingMode.EmbedDataUriOnly };
            if (!string.IsNullOrWhiteSpace(document.Header))
            {
                await converter.ParseHeader(Fields(document.Header), cancellationToken: cancellationToken);
            }

            if (!string.IsNullOrWhiteSpace(document.Footer))
            {
                await converter.ParseFooter(Fields(document.Footer), cancellationToken: cancellationToken);
            }

            await converter.ParseBody(document.Html, cancellationToken);
            foreach (var part in main.HeaderParts.Select(p => (OpenXmlPartRootElement?)p.Header).Concat(main.FooterParts.Select(p => (OpenXmlPartRootElement?)p.Footer)).OfType<OpenXmlPartRootElement>())
            {
                PageFields(part);
            }

            main.Document.Save();
        }

        return stream.ToArray();
    }

    // millimetres to twentieths of a point
    private static uint Twips(double mm) => (uint)Math.Round(mm * 1440 / 25.4);

    private static SectionProperties Section(PdfPageSettings page)
    {
        var (width, height) = page.Paper switch
        {
            PdfPaperSize.A3 => (297, 420),
            PdfPaperSize.A5 => (148, 210),
            PdfPaperSize.Letter => (215.9, 279.4),
            PdfPaperSize.Legal => (215.9, 355.6),
            _ => (210d, 297d),
        };
        if (page.Landscape)
        {
            (width, height) = (height, width);
        }

        return new SectionProperties(
            new PageSize { Width = Twips(width), Height = Twips(height), Orient = page.Landscape ? PageOrientationValues.Landscape : PageOrientationValues.Portrait },
            new PageMargin
            {
                Top = (int)Twips(page.MarginTop), Bottom = (int)Twips(page.MarginBottom), Left = Twips(page.MarginLeft), Right = Twips(page.MarginRight),
                Header = Twips(Math.Min(page.MarginTop / 2, 12.5)), Footer = Twips(Math.Min(page.MarginBottom / 2, 12.5)), Gutter = 0,
            });
    }

    private static string Fields(string html) => PagesElement().Replace(PageElement().Replace(html, PageMarker), PagesMarker);

    // a run with a marker becomes the runs around it and a field Word fills in
    private static void PageFields(OpenXmlPartRootElement part)
    {
        foreach (var text in part.Descendants<Text>().Where(t => t.Text.Contains('⟦')).ToList())
        {
            if (text.Parent is not Run run)
            {
                continue;
            }

            foreach (var piece in Markers().Split(text.Text).Where(p => p.Length > 0))
            {
                var field = piece switch { PageMarker => " PAGE ", PagesMarker => " NUMPAGES ", _ => null };
                if (field is null)
                {
                    var copy = (Run)run.CloneNode(true);
                    copy.RemoveAllChildren<Text>();
                    copy.AppendChild(new Text(piece) { Space = SpaceProcessingModeValues.Preserve });
                    run.InsertBeforeSelf(copy);
                }
                else
                {
                    run.InsertBeforeSelf(new SimpleField(new Run(new Text("1"))) { Instruction = field });
                }
            }

            run.Remove();
        }
    }

    [GeneratedRegex("""<(\w+)[^>]*\bclass\s*=\s*["'][^"']*\bpageNumber\b[^"']*["'][^>]*>\s*</\1>""", RegexOptions.IgnoreCase)]
    private static partial Regex PageElement();

    [GeneratedRegex("""<(\w+)[^>]*\bclass\s*=\s*["'][^"']*\btotalPages\b[^"']*["'][^>]*>\s*</\1>""", RegexOptions.IgnoreCase)]
    private static partial Regex PagesElement();

    [GeneratedRegex("(⟦(?:PAGE|NUMPAGES)⟧)")]
    private static partial Regex Markers();
}
