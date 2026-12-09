using Coworkee.Contracts.Data;
using Coworkee.Contracts.Pdf;
using Coworkee.OData.Transfer;
using Microsoft.Extensions.Options;

namespace Coworkee.Pdf;

/// <summary>
/// PDF, Word and HTML exports: the rows of a list, up to <see cref="PdfOptions.MaxListRows"/>, rendered with a list template (<see cref="CorePdfTemplates.List"/>
/// by default). Word and HTML need no renderer.
/// </summary>
internal sealed class PdfExportWriter(IPdfTemplateService templates, IPdfRenderer renderer, IOptions<PdfOptions> options, TimeProvider clock) : IExportPdfWriter
{
    public bool Available => templates.Available;

    public bool Supports(ExportFileFormat format) => options.Value.Formats(templates.Available).Contains(format);

    public Task<byte[]> WriteAsync(ExportTable table, string? template, CancellationToken cancellationToken) => WriteAsync(table, template, ExportFileFormat.Pdf, cancellationToken);

    public async Task<byte[]> WriteAsync(ExportTable table, string? template, ExportFileFormat format, CancellationToken cancellationToken)
    {
        var key = template ?? CorePdfTemplates.List;
        // an unknown or a document template: the query names something the export cannot render
        if (await templates.ResolveAsync(key, cancellationToken) is not { Kind: PdfTemplateKind.List } list)
        {
            throw new Microsoft.OData.ODataException($"There is no PDF list template {key}.");
        }

        var rows = table.Rows.Take(Math.Max(0, options.Value.MaxListRows))
            .Select((cells, i) => new ListRow(cells) { Values = i < table.Values.Count ? table.Values[i] : [] }).ToList();
        var model = new ListModel(table.Title, table.Headers, rows, Math.Max(table.Total, rows.Count), RecordModel.Stamp(clock.GetUtcNow())) { Fields = table.Fields };
        var perPart = Math.Max(1, options.Value.ListRowsPerPart);
        if (format != ExportFileFormat.Pdf || rows.Count <= perPart)
        {
            return await templates.RenderContentAsync(list.Content, model, format, cancellationToken);
        }

        // one after the other: Gotenberg prints one document at a time anyway
        var chunks = rows.Chunk(perPart).ToList();
        var files = new List<byte[]>(chunks.Count);
        for (var i = 0; i < chunks.Count; i++)
        {
            var part = new ListPart(i + 1, chunks.Count, i * perPart + 1, i * perPart + chunks[i].Length, rows.Count);
            files.Add(await templates.RenderContentAsync(list.Content, model with { Rows = chunks[i], Part = part }, format, cancellationToken));
        }

        return await renderer.MergeAsync(files, cancellationToken);
    }
}
