using System.Text;
using System.Text.Json;
using Coworkee.Contracts.Data;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Mailing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Coworkee.Pdf;

internal sealed class PdfTemplateService(
    CoworkeeDbContext db, PdfTemplateDefinitions definitions, IPdfRenderer renderer, IOptions<PdfOptions> options, IServiceProvider services) : IPdfTemplateService
{
    private const int LoopLimit = 100_000;

    public bool Available => renderer.Available;

    public async Task<PdfTemplateDefinition?> ResolveAsync(string key, CancellationToken cancellationToken)
    {
        var code = definitions.Find(key);
        // the query filter keeps the tenant's own rows
        var stored = await db.Set<PdfTemplate>().AsNoTracking().FirstOrDefaultAsync(t => t.Key == key, cancellationToken);
        return stored is null ? code : ToDefinition(stored, code);
    }

    public async Task<byte[]> RenderAsync(string key, object model, CancellationToken cancellationToken) =>
        await RenderContentAsync((await ResolveAsync(key, cancellationToken) ?? throw new ArgumentException($"PDF template '{key}' is not defined.", nameof(key))).Content,
            model, cancellationToken);

    public async Task<byte[]> RenderContentAsync(PdfTemplateContent content, object model, CancellationToken cancellationToken) =>
        await renderer.RenderAsync(await RenderHtmlAsync(content, model, cancellationToken), cancellationToken);

    public async Task<byte[]> RenderAsync(string key, object model, ExportFileFormat format, CancellationToken cancellationToken) =>
        await RenderContentAsync((await ResolveAsync(key, cancellationToken) ?? throw new ArgumentException($"PDF template '{key}' is not defined.", nameof(key))).Content,
            model, format, cancellationToken);

    public async Task<byte[]> RenderContentAsync(PdfTemplateContent content, object model, ExportFileFormat format, CancellationToken cancellationToken)
    {
        var document = await RenderHtmlAsync(content, model, cancellationToken);
        return format switch
        {
            ExportFileFormat.Pdf => await renderer.RenderAsync(document, cancellationToken),
            ExportFileFormat.Docx => await WordDocuments.FromHtmlAsync(document, cancellationToken),
            ExportFileFormat.Html => Page(document.Html),
            _ => throw new ArgumentException($"Templates render PDF, Word or HTML, not {format}.", nameof(format)),
        };
    }

    // a page of its own: a snippet gets a document around it; the byte order mark keeps the umlauts of a saved file without a charset
    internal static byte[] Page(string html) =>
        [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(html.Contains("<html", StringComparison.OrdinalIgnoreCase)
            ? html
            : $"<!DOCTYPE html><html><head><meta charset=\"utf-8\"></head><body>{html}</body></html>")];

    public async Task<PdfDocument> RenderHtmlAsync(PdfTemplateContent content, object model, CancellationToken cancellationToken)
    {
        var script = TemplateScript.Model(model, escape: true);
        // {{ t "Shipper" }}: a text of the template in the reader's language (the app's translations), escaped like the model's texts
        var translate = OData.Transfer.ReadableValues.Translator(services);
        Scriban.Runtime.ScriptObjectExtensions.Import(script, "t", new Func<string, string>(text => System.Net.WebUtility.HtmlEncode(translate(text))));
        // a list loops over every row of an export, an invoice over its lines; the limit only stops a template that loops forever
        var loops = Math.Max(LoopLimit, options.Value.MaxListRows * 2);
        return new PdfDocument(await TemplateScript.RenderAsync(content.Body, script, "PDF template", loops))
        {
            Header = string.IsNullOrWhiteSpace(content.Header) ? null : await TemplateScript.RenderAsync(content.Header, script, "PDF header", loops),
            Footer = string.IsNullOrWhiteSpace(content.Footer) ? null : await TemplateScript.RenderAsync(content.Footer, script, "PDF footer", loops),
            Page = content.Page ?? Contracts.Pdf.PdfPageSettings.Default,
        };
    }

    /// <summary>A stored template as a definition; its test data is its sample model, else that of the code template it overrides.</summary>
    internal static PdfTemplateDefinition ToDefinition(PdfTemplate stored, PdfTemplateDefinition? code) =>
        new(stored.Key, stored.DisplayName, stored.Kind, new PdfTemplateContent(stored.Body, stored.Header, stored.Footer, stored.Page),
            Sample(stored.SampleData) ?? code?.SampleModel ?? new Dictionary<string, object?>())
        {
            // a code template keeps the set of its code, like its kind
            EntitySet = code is null ? stored.EntitySet : code.EntitySet,
        };

    internal static object? Sample(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        using var document = JsonDocument.Parse(json);
        return document.RootElement.ValueKind == JsonValueKind.Object ? document.RootElement.Clone() : null;
    }
}
