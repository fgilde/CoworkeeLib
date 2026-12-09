using Coworkee.Contracts.Data;

namespace Coworkee.OData.Transfer;

/// <summary>
/// Writes the PDF, Word or HTML file of an export from a list template (the Pdf module implements it; OData cannot reference it). Without an implementation,
/// or while it does not <see cref="Supports"/> a format, exports refuse that format and the clients do not offer it.
/// </summary>
public interface IExportPdfWriter
{
    /// <summary>A PDF renderer is configured.</summary>
    bool Available { get; }

    /// <param name="template">The key of the list template; null renders the default.</param>
    Task<byte[]> WriteAsync(ExportTable table, string? template, CancellationToken cancellationToken);

    /// <summary>Whether <paramref name="format"/> can be written now; an implementation of earlier versions writes PDF only.</summary>
    bool Supports(ExportFileFormat format) => format == ExportFileFormat.Pdf && Available;

    /// <summary>The file of <paramref name="format"/> (<see cref="ExportFileFormat.Pdf"/>, <see cref="ExportFileFormat.Docx"/> or <see cref="ExportFileFormat.Html"/>).</summary>
    Task<byte[]> WriteAsync(ExportTable table, string? template, ExportFileFormat format, CancellationToken cancellationToken) =>
        format == ExportFileFormat.Pdf ? WriteAsync(table, template, cancellationToken) : throw new NotSupportedException($"{GetType().Name} writes no {format}.");
}

/// <summary>
/// The rows of an export as text for people (<see cref="ReadableValues"/>), in the columns and with the headers of the list; <paramref name="Title"/> is the set's
/// title (<see cref="ODataEntityRegistration.Title"/>) and <paramref name="Total"/> counts the rows the query matched.
/// </summary>
public sealed record ExportTable(string Title, IReadOnlyList<string> Headers, IReadOnlyList<IReadOnlyList<string?>> Rows, int Total)
{
    /// <summary>The fields of the columns as the OData route names them.</summary>
    public IReadOnlyList<string> Fields { get; init; } = [];

    /// <summary>The values of <see cref="Rows"/> as they are stored, in the same order.</summary>
    public IReadOnlyList<IReadOnlyList<object?>> Values { get; init; } = [];
}
