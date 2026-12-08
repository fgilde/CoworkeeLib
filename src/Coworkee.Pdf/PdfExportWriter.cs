using System.Globalization;
using Coworkee.Contracts.Pdf;
using Coworkee.OData.Transfer;
using Microsoft.Extensions.Options;

namespace Coworkee.Pdf;

/// <summary>PDF exports: the rows of a list, up to <see cref="PdfOptions.MaxListRows"/>, rendered with a list template (<see cref="CorePdfTemplates.List"/> by default).</summary>
internal sealed class PdfExportWriter(IPdfTemplateService templates, IOptions<PdfOptions> options, TimeProvider clock) : IExportPdfWriter
{
    public bool Available => templates.Available;

    public async Task<byte[]> WriteAsync(ExportTable table, string? template, CancellationToken cancellationToken)
    {
        var key = template ?? CorePdfTemplates.List;
        // an unknown or a document template: the query names something the export cannot render
        if (await templates.ResolveAsync(key, cancellationToken) is not { Kind: PdfTemplateKind.List } list)
        {
            throw new Microsoft.OData.ODataException($"There is no PDF list template {key}.");
        }

        var rows = table.Rows.Take(Math.Max(0, options.Value.MaxListRows)).Select(cells => new ListRow(cells)).ToList();
        var model = new ListModel(table.Title, table.Headers, rows, Math.Max(table.Total, rows.Count),
            clock.GetUtcNow().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " UTC");
        return await templates.RenderContentAsync(list.Content, model, cancellationToken);
    }
}
