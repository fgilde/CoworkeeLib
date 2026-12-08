using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using Coworkee.Contracts.Pdf;
using Microsoft.Extensions.Options;

namespace Coworkee.Pdf;

/// <summary>Gotenberg's route <c>/forms/chromium/convert/html</c>: the HTML as index.html, header and footer as their own documents, the assets beside them.</summary>
internal sealed class GotenbergPdfRenderer(HttpClient http, IOptions<PdfOptions> options) : IPdfRenderer
{
    public const string HttpClientName = "coworkee-gotenberg";

    public bool Available => Address is not null;

    private Uri? Address => Uri.TryCreate(options.Value.GotenbergUrl, UriKind.Absolute, out var address) ? address : null;

    public async Task<byte[]> RenderAsync(PdfDocument document, CancellationToken cancellationToken)
    {
        var address = Address ?? throw new PdfRenderException("No PDF renderer is configured (ConnectionStrings:gotenberg or Coworkee:Pdf:GotenbergUrl).");
        using var form = new MultipartFormDataContent();
        form.Add(Html(document.Html), "files", "index.html");
        if (!string.IsNullOrWhiteSpace(document.Header))
        {
            form.Add(Html(Margin(document.Header, document.Page)), "files", "header.html");
        }

        if (!string.IsNullOrWhiteSpace(document.Footer))
        {
            form.Add(Html(Margin(document.Footer, document.Page)), "files", "footer.html");
        }

        foreach (var asset in document.Assets)
        {
            form.Add(new ByteArrayContent(asset.Content), "files", Path.GetFileName(asset.FileName));
        }

        foreach (var (name, value) in Fields(document.Page))
        {
            form.Add(new StringContent(value), name);
        }

        return await PostAsync(address, "forms/chromium/convert/html", form, cancellationToken);
    }

    /// <summary>Gotenberg's route <c>/forms/pdfengines/merge</c>: it merges the files in the order of their names.</summary>
    public async Task<byte[]> MergeAsync(IReadOnlyList<byte[]> files, CancellationToken cancellationToken)
    {
        var address = Address ?? throw new PdfRenderException("No PDF renderer is configured (ConnectionStrings:gotenberg or Coworkee:Pdf:GotenbergUrl).");
        using var form = new MultipartFormDataContent();
        for (var i = 0; i < files.Count; i++)
        {
            var content = new ByteArrayContent(files[i]);
            content.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            form.Add(content, "files", $"{i:D5}.pdf");
        }

        return await PostAsync(address, "forms/pdfengines/merge", form, cancellationToken);
    }

    private async Task<byte[]> PostAsync(Uri address, string route, MultipartFormDataContent form, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(options.Value.Timeout);
        try
        {
            using var response = await http.PostAsync(new Uri(address, route), form, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                var reason = await response.Content.ReadAsStringAsync(timeout.Token);
                throw new PdfRenderException($"Gotenberg refused the document ({(int)response.StatusCode}): {reason[..Math.Min(reason.Length, 500)]}");
            }

            return await response.Content.ReadAsByteArrayAsync(timeout.Token);
        }
        catch (Exception exception) when (exception is HttpRequestException || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            throw new PdfRenderException($"Gotenberg at {address.Authority} did not render the document: {exception.Message}", exception);
        }
    }

    /// <summary>Paper and margins in millimetres (Gotenberg takes units), landscape, backgrounds printed.</summary>
    internal static IEnumerable<(string Name, string Value)> Fields(PdfPageSettings page)
    {
        var (width, height) = page.Paper switch
        {
            PdfPaperSize.A3 => (297, 420),
            PdfPaperSize.A5 => (148, 210),
            PdfPaperSize.Letter => (215.9, 279.4),
            PdfPaperSize.Legal => (215.9, 355.6),
            _ => (210d, 297d),
        };
        return
        [
            ("paperWidth", Mm(width)), ("paperHeight", Mm(height)),
            ("marginTop", Mm(page.MarginTop)), ("marginBottom", Mm(page.MarginBottom)), ("marginLeft", Mm(page.MarginLeft)), ("marginRight", Mm(page.MarginRight)),
            ("landscape", page.Landscape ? "true" : "false"), ("printBackground", "true"),
        ];
    }

    private static string Mm(double value) => value.ToString("0.##", CultureInfo.InvariantCulture) + "mm";

    // Chromium draws header and footer at 0 margin in a tiny font: a snippet gets the page's side margins and a readable size; a whole document stays as it is.
    // The body of a header or footer shrinks to its content whatever its width says, so the snippet sits in a div of full width (else right-aligned parts land on the left)
    internal static string Margin(string snippet, PdfPageSettings page) =>
        snippet.Contains("<html", StringComparison.OrdinalIgnoreCase) ? snippet
            : $"<!DOCTYPE html><html><head><style>body{{margin:0;font-family:-apple-system,'Segoe UI',Roboto,Helvetica,Arial,sans-serif;font-size:9px;color:#555;-webkit-print-color-adjust:exact}}.coworkee-band{{width:100%;box-sizing:border-box;padding:0 {Mm(page.MarginRight)} 0 {Mm(page.MarginLeft)}}}</style></head><body><div class=\"coworkee-band\">{snippet}</div></body></html>";

    // a byte order mark: Chromium reads the file as UTF-8 whether or not the HTML names its charset
    private static ByteArrayContent Html(string html)
    {
        var content = new ByteArrayContent([.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(html)]);
        content.Headers.ContentType = new MediaTypeHeaderValue("text/html") { CharSet = "utf-8" };
        return content;
    }
}
