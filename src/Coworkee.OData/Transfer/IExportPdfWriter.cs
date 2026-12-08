namespace Coworkee.OData.Transfer;

/// <summary>
/// Writes the PDF of an export from a list template (the Pdf module implements it; OData cannot reference it). Without an implementation, or while it is
/// not <see cref="Available"/>, exports refuse the format pdf and the clients do not offer it.
/// </summary>
public interface IExportPdfWriter
{
    /// <summary>A renderer is configured.</summary>
    bool Available { get; }

    /// <param name="template">The key of the list template; null renders the default.</param>
    Task<byte[]> WriteAsync(ExportTable table, string? template, CancellationToken cancellationToken);
}

/// <summary>The rows of an export as text, in the columns and with the headers of the list; <paramref name="Total"/> counts the rows the query matched.</summary>
public sealed record ExportTable(string Title, IReadOnlyList<string> Headers, IReadOnlyList<IReadOnlyList<string?>> Rows, int Total);
