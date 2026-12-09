using Coworkee.Contracts.Data;

namespace Coworkee.Pdf;

/// <summary>
/// Where the PDFs are rendered and what documents offer (<c>Coworkee:Pdf</c>); the Aspire app host gives the services with this module
/// <c>ConnectionStrings:gotenberg</c>.
/// </summary>
public sealed class PdfOptions
{
    public const string Section = "Coworkee:Pdf";

    /// <summary>The name of the connection string with Gotenberg's address, e.g. <c>http://gotenberg:3000</c>.</summary>
    public const string ConnectionStringName = "gotenberg";

    /// <summary>Gotenberg's address; without one the connection string <see cref="ConnectionStringName"/>. Neither: nothing is rendered, PDF exports are not offered.</summary>
    public string? GotenbergUrl { get; set; }

    /// <summary>How long one PDF may take.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(2);

    /// <summary>The most rows a PDF export lists; the list template says when there were more.</summary>
    public int MaxListRows { get; set; } = 5000;

    /// <summary>
    /// The most rows of a PDF export rendered in one go; a longer list renders in parts of this many rows, merged into one file (Chromium fails to print a
    /// single document of a few thousand table rows). Each part's footer names its rows, its page numbers count within the part.
    /// </summary>
    public int ListRowsPerPart { get; set; } = 1000;

    /// <summary>The most records one bulk download (<c>POST /api/v1/documents/{set}</c>) renders.</summary>
    public int MaxBulkDocuments { get; set; } = 200;

    /// <summary>
    /// The formats documents and template exports are offered in, of <see cref="ExportFileFormat.Pdf"/>, <see cref="ExportFileFormat.Docx"/> and
    /// <see cref="ExportFileFormat.Html"/>; null: all three. PDF also needs Gotenberg.
    /// </summary>
    public ExportFileFormat[]? DocumentFormats { get; set; }

    internal static readonly ExportFileFormat[] AllDocumentFormats = [ExportFileFormat.Pdf, ExportFileFormat.Docx, ExportFileFormat.Html];

    /// <summary>The formats offered now: those configured, PDF only while a renderer is <paramref name="pdf"/>.</summary>
    internal IReadOnlyList<ExportFileFormat> Formats(bool pdf) =>
        [.. AllDocumentFormats.Where(f => (DocumentFormats ?? AllDocumentFormats).Contains(f) && (f != ExportFileFormat.Pdf || pdf))];
}
