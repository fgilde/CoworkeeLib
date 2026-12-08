using Coworkee.Contracts.Pdf;

namespace Coworkee.Pdf;

/// <summary>The library's templates: <see cref="List"/>, what PDF exports render.</summary>
internal sealed class CorePdfTemplates : IPdfTemplateContributor
{
    /// <summary>The default list template of PDF exports.</summary>
    public const string List = "Data.List";

    internal const string ListFooter =
        "<div style=\"display:flex;justify-content:space-between\"><span>{{ title }}</span><span><span class=\"pageNumber\"></span> / <span class=\"totalPages\"></span></span></div>";

    public void Define(PdfTemplateContext context) =>
        context.AddEmbedded(typeof(CorePdfTemplates).Assembly, List, "List", PdfTemplateKind.List, ListModel.Sample, footer: ListFooter,
            page: new PdfPageSettings(Landscape: true, MarginTop: 15, MarginBottom: 18, MarginLeft: 12, MarginRight: 12));
}

/// <summary>
/// The model of a list template: <c>title</c>, <c>columns</c> (header texts), <c>rows</c> (each with <c>cells</c>, the texts in the order of the columns),
/// <c>total</c> (rows the query matched), <c>shown</c>, <c>truncated</c> and <c>generated</c> (when, as text).
/// </summary>
public sealed record ListModel(string Title, IReadOnlyList<string> Columns, IReadOnlyList<ListRow> Rows, int Total, string Generated)
{
    public int Shown => Rows.Count;

    public bool Truncated => Total > Rows.Count;

    internal static ListModel Sample { get; } = new("Products", ["Name", "Brand", "Price", "In stock"],
    [
        new(["Espresso machine", "Brewster", "349.00", "✓"]),
        new(["Milk frother", "Brewster", "59.90", "✓"]),
        new(["Grinder", "Mahlwerk", "129.00", string.Empty]),
    ], 3, "2026-12-08 09:30 UTC");
}

public sealed record ListRow(IReadOnlyList<string?> Cells);
