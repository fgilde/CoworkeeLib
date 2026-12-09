using System.IO.Compression;
using System.Text.Json;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Data;
using Coworkee.Contracts.Pdf;
using Coworkee.Core.Results;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Mailing;
using Coworkee.OData;
using Coworkee.OData.Transfer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Scriban.Syntax;

namespace Coworkee.Pdf;

/// <summary>
/// Documents of records: a document template bound to the set (or to every set, like the record sheet) rendered with the record as the set's export reads it,
/// as PDF, Word or HTML. The set's view permission, row filters, hidden properties and the tenant apply (<see cref="DataRecords"/>).
/// </summary>
internal sealed class DocumentHandlers(
    CoworkeeDbContext db, PdfTemplateDefinitions definitions, IPdfTemplateService templates, IPdfRenderer renderer, DataRecords records, ODataEntityRegistry registry,
    IOptions<PdfOptions> options, TimeProvider clock, IServiceProvider services)
    : IHandler<GetDocumentOptionsQuery, Result<DocumentOptionsDto>>,
      IHandler<RenderDocumentQuery, Result<ExportFile>>,
      IHandler<RenderDocumentsQuery, Result<ExportFile>>,
      IHandler<GetDocumentSetsQuery, Result<IReadOnlyList<DocumentSetDto>>>,
      IHandler<GetDocumentSampleQuery, Result<DocumentSampleDto>>,
      IHandler<SearchDocumentRecordsQuery, Result<IReadOnlyList<DocumentRecordDto>>>
{
    internal static readonly Error RecordNotFound = Error.NotFound("pdf.record_not_found", "The record does not exist or you may not see it.");
    internal static readonly Error NoDocuments = Error.NotFound("pdf.no_documents", "This data set offers no documents.");

    private static readonly JsonSerializerOptions SampleJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower, WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public async Task<Result<DocumentOptionsDto>> HandleAsync(GetDocumentOptionsQuery query, CancellationToken cancellationToken)
    {
        if (await records.CheckAsync(query.EntitySet, cancellationToken) is { } error)
        {
            return error;
        }

        var entity = registry.Find(query.EntitySet)!;
        var offered = entity.Documents ? await TemplatesOfAsync(entity.EntitySet, cancellationToken) : [];
        return new DocumentOptionsDto(offered, options.Value.Formats(renderer.Available), Math.Max(1, options.Value.MaxBulkDocuments));
    }

    public async Task<Result<ExportFile>> HandleAsync(RenderDocumentQuery query, CancellationToken cancellationToken)
    {
        var prepared = await PrepareAsync(query.EntitySet, query.Template, query.Format, cancellationToken);
        if (!prepared.IsSuccess)
        {
            return prepared.Error!;
        }

        var (entity, template, format) = prepared.Value;
        var read = await records.ReadAsync(entity.EntitySet, [query.Key], cancellationToken);
        if (!read.IsSuccess)
        {
            return read.Error!;
        }

        if (read.Value.FirstOrDefault() is not { } record)
        {
            return RecordNotFound;
        }

        var model = RecordModel.From(Title(entity), record, clock.GetUtcNow());
        var file = await RenderAsync(template, model, format, cancellationToken);
        return file.IsSuccess ? new ExportFile(file.Value, DataExport.ContentType(format), FileName($"{DocumentName(entity, template)} - {model.Title}", format)) : file.Error!;
    }

    // ponytail: one render per record in a row; Gotenberg takes ~100 ms a page, MaxBulkDocuments keeps a request bounded. Render in parallel if bulk gets slow.
    public async Task<Result<ExportFile>> HandleAsync(RenderDocumentsQuery query, CancellationToken cancellationToken)
    {
        var request = query.Request;
        var keys = request.Keys.Where(k => !string.IsNullOrWhiteSpace(k)).Distinct(StringComparer.Ordinal).ToList();
        var max = Math.Max(1, options.Value.MaxBulkDocuments);
        if (keys.Count > max)
        {
            return Error.Validation(nameof(DocumentsRequest.Keys), $"At most {max} records at once.");
        }

        if (request.Merge && request.Format != ExportFileFormat.Pdf)
        {
            return Error.Validation(nameof(DocumentsRequest.Merge), "Only PDFs can be merged into one file.");
        }

        var prepared = await PrepareAsync(query.EntitySet, request.Template, request.Format, cancellationToken);
        if (!prepared.IsSuccess)
        {
            return prepared.Error!;
        }

        var (entity, template, format) = prepared.Value;
        var read = await records.ReadAsync(entity.EntitySet, keys, cancellationToken);
        if (!read.IsSuccess)
        {
            return read.Error!;
        }

        if (read.Value.Count == 0)
        {
            return RecordNotFound;
        }

        var files = new List<(string Name, byte[] Content)>();
        var (set, name) = (Title(entity), DocumentName(entity, template));
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var record in read.Value)
        {
            var model = RecordModel.From(set, record, clock.GetUtcNow());
            var file = await RenderAsync(template, model, format, cancellationToken);
            if (!file.IsSuccess)
            {
                return file.Error!;
            }

            files.Add((Unique(FileName($"{name} - {model.Title}", format), taken), file.Value));
        }

        if (request.Merge)
        {
            try
            {
                return new ExportFile(await renderer.MergeAsync([.. files.Select(f => f.Content)], cancellationToken), DataExport.PdfContentType, FileName(name, format));
            }
            catch (PdfRenderException exception)
            {
                return Error.Unexpected("pdf.render_failed", exception.Message);
            }
        }

        return new ExportFile(Zip(files), "application/zip", FileName(name, null));
    }

    public async Task<Result<IReadOnlyList<DocumentSetDto>>> HandleAsync(GetDocumentSetsQuery query, CancellationToken cancellationToken)
    {
        var sets = await SetsAsync(cancellationToken);
        return sets.IsSuccess ? sets.Value.Select(set => new DocumentSetDto(set, registry.Find(set)!.Title)).ToList() : sets.Error!;
    }

    public async Task<Result<DocumentSampleDto>> HandleAsync(GetDocumentSampleQuery query, CancellationToken cancellationToken)
    {
        var sample = await SampleAsync(services, records, registry, clock.GetUtcNow(), query.EntitySet, cancellationToken);
        if (!sample.IsSuccess)
        {
            return sample.Error!;
        }

        return new DocumentSampleDto(JsonSerializer.Serialize(sample.Value, SampleJson), MailTemplateVariables.From(TemplateScript.Model(sample.Value, escape: false)));
    }

    public async Task<Result<IReadOnlyList<DocumentRecordDto>>> HandleAsync(SearchDocumentRecordsQuery query, CancellationToken cancellationToken)
    {
        var found = await records.SearchAsync(query.EntitySet, query.Search, 20, cancellationToken);
        return found.IsSuccess ? found.Value.Select(r => new DocumentRecordDto(r.Key, r.Text)).ToList() : found.Error!;
    }

    /// <summary>A record of the set with a sample value per field the user may read; the editor's test data and placeholders of templates bound to it.</summary>
    internal static async Task<Result<RecordModel>> SampleAsync(
        IServiceProvider services, DataRecords records, ODataEntityRegistry registry, DateTimeOffset now, string entitySet, CancellationToken cancellationToken)
    {
        var fields = await records.FieldsAsync(entitySet, cancellationToken);
        return fields.IsSuccess ? RecordModel.Sample(Title(services, registry.Find(entitySet)!), fields.Value, now) : fields.Error!;
    }

    /// <summary>The model of a record for a template: the record as the set's export reads it for the current user.</summary>
    internal static async Task<Result<RecordModel>> ModelAsync(
        IServiceProvider services, DataRecords records, ODataEntityRegistry registry, DateTimeOffset now, string entitySet, string key, CancellationToken cancellationToken)
    {
        var read = await records.ReadAsync(entitySet, [key], cancellationToken);
        return !read.IsSuccess ? read.Error!
            : read.Value.FirstOrDefault() is { } record ? RecordModel.From(Title(services, registry.Find(entitySet)!), record, now)
            : RecordNotFound;
    }

    /// <summary>The set's title in the reader's language (<see cref="ODataEntityRegistration.Title"/>).</summary>
    internal static string Title(IServiceProvider services, ODataEntityRegistration entity) => ReadableValues.Translator(services)(entity.Title);

    internal async Task<Result<IReadOnlyList<string>>> SetsAsync(CancellationToken cancellationToken)
    {
        var sets = new List<string>();
        foreach (var entity in registry.Entities.Where(e => e.Documents).OrderBy(e => e.EntitySet, StringComparer.OrdinalIgnoreCase))
        {
            if (await records.CheckAsync(entity.EntitySet, cancellationToken) is null)
            {
                sets.Add(entity.EntitySet);
            }
        }

        return sets;
    }

    /// <summary>The set (permission checked, documents on), the template (bound to the set or to every set) and an offered format.</summary>
    private async Task<Result<(ODataEntityRegistration Entity, PdfTemplateDefinition Template, ExportFileFormat Format)>> PrepareAsync(
        string entitySet, string? key, ExportFileFormat? format, CancellationToken cancellationToken)
    {
        if (await records.CheckAsync(entitySet, cancellationToken) is { } error)
        {
            return error;
        }

        var entity = registry.Find(entitySet)!;
        if (!entity.Documents)
        {
            return NoDocuments;
        }

        var offered = options.Value.Formats(renderer.Available);
        var chosen = format ?? offered.FirstOrDefault();
        if (!offered.Contains(chosen))
        {
            return chosen == ExportFileFormat.Pdf && !renderer.Available ? PdfTemplateHandlers.Unavailable : Error.Validation("Format", "This format is not offered.");
        }

        key ??= (await TemplatesOfAsync(entity.EntitySet, cancellationToken)).FirstOrDefault()?.Key;
        if (key is null || await templates.ResolveAsync(key, cancellationToken) is not { Kind: PdfTemplateKind.Document } template || !Binds(template.EntitySet, entity.EntitySet))
        {
            return PdfTemplateHandlers.NotFound;
        }

        return (entity, template, chosen);
    }

    private string Title(ODataEntityRegistration entity) => Title(services, entity);

    /// <summary>What a document is called: the template's name, or for a template of every set (the record sheet) the set's title, in the reader's language.</summary>
    private string DocumentName(ODataEntityRegistration entity, PdfTemplateDefinition template) =>
        template.EntitySet == DocumentSets.Any ? Title(entity) : ReadableValues.Translator(services)(template.DisplayName);

    private async Task<Result<byte[]>> RenderAsync(PdfTemplateDefinition template, RecordModel model, ExportFileFormat format, CancellationToken cancellationToken)
    {
        try
        {
            return await templates.RenderContentAsync(template.Content, model, format, cancellationToken);
        }
        catch (Exception exception) when (exception is ScriptRuntimeException or InvalidOperationException)
        {
            return Error.Unexpected("pdf.render_failed", exception.Message);
        }
    }

    /// <summary>The document templates of the set: its own first, then those for every set, each by name.</summary>
    private async Task<List<PdfTemplateOptionDto>> TemplatesOfAsync(string entitySet, CancellationToken cancellationToken)
    {
        var stored = await db.Set<PdfTemplate>().AsNoTracking().Where(t => t.Kind == PdfTemplateKind.Document)
            .Select(t => new { t.Key, t.DisplayName, t.EntitySet }).ToListAsync(cancellationToken);
        var byKey = stored.ToDictionary(t => t.Key, StringComparer.Ordinal);
        return
        [
            .. definitions.All.Where(d => d.Kind == PdfTemplateKind.Document).Select(d => (d.Key, Name: byKey.GetValueOrDefault(d.Key)?.DisplayName ?? d.DisplayName, d.EntitySet))
                .Concat(stored.Where(s => definitions.Find(s.Key) is null).Select(s => (s.Key, Name: s.DisplayName, s.EntitySet)))
                .Where(t => Binds(t.EntitySet, entitySet))
                .OrderBy(t => t.EntitySet == DocumentSets.Any).ThenBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(t => new PdfTemplateOptionDto(t.Key, t.Name)),
        ];
    }

    private static bool Binds(string? templateSet, string entitySet) =>
        templateSet == DocumentSets.Any || string.Equals(templateSet, entitySet, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// A file name of <paramref name="name"/> without the characters file systems refuse (those of Windows too, where the file usually lands, whatever the server
    /// runs on), at most 150 characters before the extension.
    /// </summary>
    internal static string FileName(string name, ExportFileFormat? format)
    {
        var clean = string.Concat(name.Where(c => !RefusedInFileNames.Contains(c) && !char.IsControl(c))).Trim().TrimEnd('.');
        clean = clean.Length == 0 ? "document" : clean[..Math.Min(clean.Length, 150)].TrimEnd(' ', '.');
        return clean + "." + (format?.ToString().ToLowerInvariant() ?? "zip");
    }

    private const string RefusedInFileNames = "<>:\"/\\|?*";

    /// <summary><paramref name="name"/>, or "name (2).ext", "name (3).ext"... when the ZIP has it already.</summary>
    internal static string Unique(string name, HashSet<string> taken)
    {
        var (stem, extension) = (Path.GetFileNameWithoutExtension(name), Path.GetExtension(name));
        var unique = name;
        for (var i = 2; !taken.Add(unique); i++)
        {
            unique = $"{stem} ({i}){extension}";
        }

        return unique;
    }

    private static byte[] Zip(List<(string Name, byte[] Content)> files)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in files)
            {
                using var entry = zip.CreateEntry(name, CompressionLevel.Fastest).Open();
                entry.Write(content);
            }
        }

        return stream.ToArray();
    }
}
