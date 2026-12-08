namespace Coworkee.Contracts.Pdf;

/// <summary>
/// A payload-free signal "a PDF template changed" that every signed-in user of the tenant follows, so the PDF choices of exports reload;
/// <c>type:PdfTemplate</c> reaches only the holders of <see cref="PdfPermissions.Templates.Manage"/>.
/// </summary>
public static class PdfTopics
{
    public const string Changed = "tenant:pdf-templates";
}
