namespace Coworkee.Contracts.Pdf;

/// <summary>Paper, orientation and margins (millimetres) of a PDF.</summary>
public sealed record PdfPageSettings(
    PdfPaperSize Paper = PdfPaperSize.A4, bool Landscape = false, double MarginTop = 20, double MarginBottom = 20, double MarginLeft = 15, double MarginRight = 15)
{
    public const double MaxMargin = 100;

    public static PdfPageSettings Default { get; } = new();
}
