namespace Coworkee.Client.Blazor.Components.Data;

public enum ExportFormat
{
    Excel,
    Csv,
    Json,
    Pdf,

    /// <summary>A Word document from a list template (Coworkee.Pdf).</summary>
    Word,

    /// <summary>The HTML of a list template (Coworkee.Pdf).</summary>
    Html,
}
