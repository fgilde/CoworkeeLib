using Coworkee.Contracts.Pdf;

namespace Coworkee.Pdf;

/// <summary>The library's templates: <see cref="List"/>, what template exports render, and <see cref="Record"/>, the record sheet of every set.</summary>
internal sealed class CorePdfTemplates : IPdfTemplateContributor
{
    /// <summary>The default list template of PDF exports.</summary>
    public const string List = "Data.List";

    /// <summary>The record sheet: title and every field the user may read, for the records of every set.</summary>
    public const string Record = "Data.Record";

    internal const string RecordFooter =
        "<div style=\"display:flex;justify-content:space-between\"><span>{{ set }} · {{ key }}</span><span><span class=\"pageNumber\"></span> / <span class=\"totalPages\"></span></span></div>";

    internal const string ListFooter =
        "<div style=\"display:flex;justify-content:space-between\"><span>{{ title }}{{ if part }} · {{ part.first }}–{{ part.last }} / {{ total }}{{ end }}</span><span><span class=\"pageNumber\"></span> / <span class=\"totalPages\"></span></span></div>";

    public void Define(PdfTemplateContext context) => context
        .AddEmbedded(typeof(CorePdfTemplates).Assembly, List, "List", PdfTemplateKind.List, ListModel.Sample, footer: ListFooter,
            page: new PdfPageSettings(Landscape: true, MarginTop: 15, MarginBottom: 18, MarginLeft: 12, MarginRight: 12))
        .AddRecordTemplate(typeof(CorePdfTemplates).Assembly, Record, "Record sheet", DocumentSets.Any, footer: RecordFooter,
            page: new PdfPageSettings(MarginTop: 18, MarginBottom: 18, MarginLeft: 18, MarginRight: 18));
}

/// <summary>
/// The model of a list template: <c>title</c> (the set's title in the reader's language), <c>columns</c> (header texts: the list's column titles, else the
/// fields' names for people), <c>fields</c> (the fields of the columns as the OData route names them), <c>rows</c> (each with <c>cells</c>, the values for
/// people in the order of the columns, and <c>values</c>, the same values as they are stored), <c>total</c> (rows the query matched), <c>shown</c>,
/// <c>truncated</c> and <c>generated</c> (when, in UTC, as text).
/// </summary>
/// <summary>The rows <see cref="First"/> to <see cref="Last"/> (counted from 1) of the <see cref="Of"/> rows of a list rendered in parts.</summary>
public sealed record ListPart(int Number, int Count, int First, int Last, int Of);

public sealed record ListModel(string Title, IReadOnlyList<string> Columns, IReadOnlyList<ListRow> Rows, int Total, string Generated)
{
    public IReadOnlyList<string> Fields { get; init; } = [];

    /// <summary>Set when a long list renders in parts (<see cref="PdfOptions.ListRowsPerPart"/>): which rows this part shows.</summary>
    public ListPart? Part { get; init; }

    public int Shown => Part?.Of ?? Rows.Count;

    public bool Truncated => Total > Shown;

    internal static ListModel Sample { get; } = new("Products", ["Name", "Brand", "Price", "In stock"],
    [
        new(["Espresso machine", "Brewster", "349.00", "Yes"]) { Values = ["Espresso machine", "Brewster", 349.00m, true] },
        new(["Milk frother", "Brewster", "59.90", "Yes"]) { Values = ["Milk frother", "Brewster", 59.90m, true] },
        new(["Grinder", "Mahlwerk", "129.00", "No"]) { Values = ["Grinder", "Mahlwerk", 129.00m, false] },
    ], 3, "2026-12-08 09:30 UTC") { Fields = ["Name", "Brand", "Price", "InStock"] };
}

/// <param name="Cells">The values for people, in the order of the columns.</param>
public sealed record ListRow(IReadOnlyList<string?> Cells)
{
    /// <summary>The values as they are stored, in the order of the columns.</summary>
    public IReadOnlyList<object?> Values { get; init; } = [];
}
