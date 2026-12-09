using System.Text.Encodings.Web;
using System.Text.Json;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Data;
using Coworkee.Contracts.Pdf;
using Coworkee.Core.Results;
using Coworkee.Core.Security;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Mailing;
using Coworkee.OData;
using Coworkee.OData.Transfer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Scriban.Syntax;

namespace Coworkee.Pdf;

/// <summary>The admin side of the templates: code templates merged with the tenant's stored ones, which override them by key.</summary>
internal sealed class PdfTemplateHandlers(
    CoworkeeDbContext db, ICurrentUser currentUser, PdfTemplateDefinitions definitions, IPdfTemplateService templates, DataRecords records, ODataEntityRegistry registry,
    IOptions<PdfOptions> options, TimeProvider clock, IServiceProvider services)
    : IHandler<GetPdfStatusQuery, Result<PdfStatusDto>>,
      IHandler<GetPdfTemplatesQuery, Result<IReadOnlyList<PdfTemplateSummaryDto>>>,
      IHandler<GetPdfTemplateQuery, Result<PdfTemplateDto>>,
      IHandler<SavePdfTemplateCommand, Result>,
      IHandler<DeletePdfTemplateCommand, Result>,
      IHandler<PreviewPdfTemplateQuery, Result<byte[]>>
{
    internal static readonly Error NotFound = Error.NotFound("pdf.template_not_found", "The PDF template does not exist.");
    internal static readonly Error Unavailable = Error.Conflict("pdf.unavailable", "PDF rendering is not configured.");

    private static readonly JsonSerializerOptions SampleJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower, WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public async Task<Result<PdfStatusDto>> HandleAsync(GetPdfStatusQuery query, CancellationToken cancellationToken)
    {
        var lists = (await AllAsync(cancellationToken)).Where(t => t.Kind == PdfTemplateKind.List)
            .OrderBy(t => t.Key != CorePdfTemplates.List).ThenBy(t => t.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .Select(t => new PdfTemplateOptionDto(t.Key, t.DisplayName)).ToList();
        return new PdfStatusDto(templates.Available, lists, options.Value.Formats(templates.Available));
    }

    public async Task<Result<IReadOnlyList<PdfTemplateSummaryDto>>> HandleAsync(GetPdfTemplatesQuery query, CancellationToken cancellationToken) =>
        (await AllAsync(cancellationToken)).OrderBy(t => t.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();

    public async Task<Result<PdfTemplateDto>> HandleAsync(GetPdfTemplateQuery query, CancellationToken cancellationToken)
    {
        var code = definitions.Find(query.Key);
        var stored = await FindAsync(query.Key, cancellationToken);
        if ((stored is null ? code : PdfTemplateService.ToDefinition(stored, code)) is not { } template)
        {
            return NotFound;
        }

        // a template of one set without own test data: a record of the set with sample values
        var model = stored?.SampleData is not { Length: > 0 } && template.EntitySet is { } set && set != DocumentSets.Any
                    && await DocumentHandlers.SampleAsync(services, records, registry, clock.GetUtcNow(), set, cancellationToken) is { IsSuccess: true } fields
            ? fields.Value
            : template.SampleModel;
        var sample = stored?.SampleData is { Length: > 0 } json ? json : JsonSerializer.Serialize(model, SampleJson);
        var page = template.Content.Page ?? PdfPageSettings.Default;
        return new PdfTemplateDto(template.Key, template.DisplayName, template.Kind, template.Content.Body, template.Content.Header, template.Content.Footer, page, sample,
            code is not null, code is not null && stored is not null, MailTemplateVariables.From(TemplateScript.Model(model, escape: false)), template.EntitySet);
    }

    public async Task<Result> HandleAsync(SavePdfTemplateCommand command, CancellationToken cancellationToken)
    {
        var request = command.Template;
        // a code template keeps its kind and set: exports and the app's code rely on its model
        var code = definitions.Find(command.Key);
        var kind = code?.Kind ?? request.Kind;
        var entitySet = code is not null ? code.EntitySet : kind == PdfTemplateKind.Document ? Blank(request.EntitySet) : null;
        if (entitySet is not null && entitySet != DocumentSets.Any)
        {
            if (registry.Find(entitySet) is not { Documents: true } entity)
            {
                return Error.Validation(nameof(SavePdfTemplateRequest.EntitySet), "Choose a data set that offers documents.");
            }

            entitySet = entity.EntitySet;
        }

        var stored = await FindAsync(command.Key, cancellationToken, tracked: true);
        if (stored is null)
        {
            stored = new PdfTemplate
            {
                TenantId = currentUser.TenantId ?? throw new InvalidOperationException("PDF templates belong to a tenant."),
                Key = command.Key,
                DisplayName = request.DisplayName,
                Body = request.Body,
            };
            db.Add(stored);
        }

        (stored.DisplayName, stored.Kind, stored.Body, stored.Header, stored.Footer, stored.Page) =
            (request.DisplayName.Trim(), kind, request.Body, Blank(request.Header), Blank(request.Footer), request.Page ?? PdfPageSettings.Default);
        stored.EntitySet = code is null ? entitySet : null;
        stored.SampleData = Blank(request.SampleData);
        return Result.Success();
    }

    public async Task<Result> HandleAsync(DeletePdfTemplateCommand command, CancellationToken cancellationToken)
    {
        if (await FindAsync(command.Key, cancellationToken, tracked: true) is not { } stored)
        {
            return definitions.Find(command.Key) is null ? NotFound : Result.Success();
        }

        db.Remove(stored);
        return Result.Success();
    }

    public async Task<Result<byte[]>> HandleAsync(PreviewPdfTemplateQuery query, CancellationToken cancellationToken)
    {
        if (query.Format == ExportFileFormat.Pdf && !templates.Available)
        {
            return Unavailable;
        }

        var request = query.Template;
        var set = Blank(query.RecordSet) ?? Blank(request.EntitySet);
        object model = PdfTemplateService.Sample(request.SampleData) ?? new Dictionary<string, object?>();
        if (Blank(query.RecordKey) is { } key)
        {
            if (set is null || set == DocumentSets.Any)
            {
                return Error.Validation(nameof(query.RecordSet), "Choose a data set.");
            }

            var record = await DocumentHandlers.ModelAsync(services, records, registry, clock.GetUtcNow(), set, key, cancellationToken);
            if (!record.IsSuccess)
            {
                return record.Error!;
            }

            model = record.Value;
        }

        try
        {
            return await templates.RenderContentAsync(new PdfTemplateContent(request.Body, Blank(request.Header), Blank(request.Footer), request.Page), model, query.Format, cancellationToken);
        }
        catch (ScriptRuntimeException exception)
        {
            return Error.Validation(nameof(request.Body), exception.Message);
        }
        catch (PdfRenderException exception)
        {
            return Error.Unexpected("pdf.render_failed", exception.Message);
        }
    }

    private async Task<List<PdfTemplateSummaryDto>> AllAsync(CancellationToken cancellationToken)
    {
        var stored = await db.Set<PdfTemplate>().AsNoTracking()
            .Select(t => new { t.Key, t.DisplayName, t.Kind, t.EntitySet, Modified = t.ModifiedAt ?? t.CreatedAt }).ToListAsync(cancellationToken);
        var byKey = stored.ToDictionary(t => t.Key, StringComparer.Ordinal);
        return
        [
            .. definitions.All.Select(d => byKey.GetValueOrDefault(d.Key) is { } s
                ? new PdfTemplateSummaryDto(d.Key, s.DisplayName, d.Kind, true, true, s.Modified, d.EntitySet)
                : new PdfTemplateSummaryDto(d.Key, d.DisplayName, d.Kind, true, false, null, d.EntitySet)),
            .. stored.Where(s => definitions.Find(s.Key) is null).Select(s => new PdfTemplateSummaryDto(s.Key, s.DisplayName, s.Kind, false, false, s.Modified, s.EntitySet)),
        ];
    }

    private Task<PdfTemplate?> FindAsync(string key, CancellationToken cancellationToken, bool tracked = false) =>
        (tracked ? db.Set<PdfTemplate>() : db.Set<PdfTemplate>().AsNoTracking()).FirstOrDefaultAsync(t => t.Key == key, cancellationToken);

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;
}
