namespace Coworkee.Pdf;

/// <summary>Where the PDFs are rendered (<c>Coworkee:Pdf</c>); the Aspire app host gives the services with this module <c>ConnectionStrings:gotenberg</c>.</summary>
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
}
