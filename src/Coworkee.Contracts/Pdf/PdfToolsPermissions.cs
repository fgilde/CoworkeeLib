namespace Coworkee.Contracts.Pdf;

/// <summary>The PDF tools (Stirling-PDF) of the app host: defined only while the app host runs them (<c>Coworkee:Services:stirlingpdf-signin</c>).</summary>
public static class PdfToolsPermissions
{
    public const string GroupName = "PdfTools";

    /// <summary>Open the PDF tools: merge, split, compress, convert, OCR, sign and more.</summary>
    public const string Use = "PdfTools.Use";
}

/// <summary>The page of the PDF tools that takes a PDF of the app (<c>GET /api/v1/pdf-tools/open</c>): the client opens it and sends the document to its origin only.</summary>
public sealed record PdfToolsPage(string Url);
