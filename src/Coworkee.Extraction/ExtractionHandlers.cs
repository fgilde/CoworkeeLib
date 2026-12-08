using System.Text;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Extraction;
using Coworkee.Core.Results;
using Coworkee.Core.Security;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Coworkee.Extraction;

/// <summary>Every request checks that the current user may read the document first: a document he may not read is not found, also its extractions.</summary>
internal sealed class ExtractionHandlers(
    CoworkeeDbContext db, ExtractionRunner runner, IDocumentTextReader reader, IDocumentDataExtractor extractor, IPermissionChecker permissions, ICurrentUser currentUser,
    IOptions<DocumentExtractionOptions> options, TimeProvider clock)
    : IHandler<GetExtractionAvailabilityQuery, Result<ExtractionAvailabilityDto>>,
      IHandler<GetDocumentExtractionQuery, Result<DocumentExtraction>>,
      IHandler<StartDocumentExtractionCommand, Result<DocumentExtraction>>,
      IHandler<SaveExtractionCorrectionsCommand, Result<DocumentExtraction>>,
      IHandler<ExtractDocumentQuery, Result<DocumentExtraction>>,
      IHandler<ReadDocumentTextQuery, Result<string>>
{
    private static readonly Error NothingYet = Error.NotFound("extraction.none", "Nothing was extracted from this document yet.");

    public async Task<Result<ExtractionAvailabilityDto>> HandleAsync(GetExtractionAvailabilityQuery query, CancellationToken cancellationToken) => new ExtractionAvailabilityDto(
        await extractor.IsAvailableAsync(cancellationToken), reader.IsAvailable, reader.ReadsWithOcr,
        await permissions.IsGrantedAsync(ExtractionPermissions.View, cancellationToken),
        await permissions.IsGrantedAsync(ExtractionPermissions.Run, cancellationToken),
        await permissions.IsGrantedAsync(ExtractionPermissions.Correct, cancellationToken));

    public async Task<Result<DocumentExtraction>> HandleAsync(GetDocumentExtractionQuery query, CancellationToken cancellationToken)
    {
        var source = new DocumentSource(query.SourceKind, query.SourceId);
        if (!await runner.CanReadAsync(source, cancellationToken))
        {
            return ExtractionRunner.NotFound;
        }

        return await FindAsync(source, query.Schema, cancellationToken) is { } stored ? stored.ToResult(query.IncludeText) : NothingYet;
    }

    public async Task<Result<DocumentExtraction>> HandleAsync(StartDocumentExtractionCommand command, CancellationToken cancellationToken)
    {
        if (!await runner.CanReadAsync(command.Source, cancellationToken))
        {
            return ExtractionRunner.NotFound;
        }

        var stored = await FindAsync(command.Source, command.SchemaKey, cancellationToken);
        if (stored is not null && (!command.Again || stored.Status is ExtractionStatus.Queued or ExtractionStatus.Running) && stored.Status != ExtractionStatus.Failed)
        {
            return stored.ToResult(includeText: false);
        }

        // code passes its schema; clients name an added one; extracting again keeps a schema only code knew
        var schema = command.Schema ?? options.Value.FindSchema(command.SchemaKey) ?? (stored is null ? null : StoredSchema(stored));
        if (schema is null)
        {
            return Error.Validation(nameof(command.SchemaKey), $"There is no schema '{command.SchemaKey}'.");
        }

        if (!await extractor.IsAvailableAsync(cancellationToken))
        {
            return Error.Forbidden("extraction.ai_unavailable", "No AI model is configured; an administrator sets one up under AI settings.");
        }

        if (stored is null)
        {
            stored = new StoredExtraction { SourceKind = command.Source.Kind, SourceId = command.Source.Id, SchemaKey = command.SchemaKey, Schema = "{}" };
            db.Add(stored);
        }

        stored.Queue(schema, command.Options, clock.GetUtcNow());
        return stored.ToResult(includeText: false);
    }

    public async Task<Result<DocumentExtraction>> HandleAsync(SaveExtractionCorrectionsCommand command, CancellationToken cancellationToken)
    {
        if (!await runner.CanReadAsync(command.Source, cancellationToken))
        {
            return ExtractionRunner.NotFound;
        }

        if (await FindAsync(command.Source, command.SchemaKey, cancellationToken) is not { } stored)
        {
            return NothingYet;
        }

        if (stored.Status != ExtractionStatus.Done)
        {
            return Error.Conflict("extraction.not_done", "Only a finished extraction can be corrected.");
        }

        stored.Corrected = command.Values.GetRawText();
        (stored.ReviewedBy, stored.ReviewedAt) = (currentUser.UserId, clock.GetUtcNow());
        return stored.ToResult(includeText: false);
    }

    public async Task<Result<DocumentExtraction>> HandleAsync(ExtractDocumentQuery query, CancellationToken cancellationToken)
    {
        var result = await runner.RunAsync(query.Source, query.Schema, query.Options, cancellationToken);
        return result.IsSuccess ? result.Value with { FinishedAt = clock.GetUtcNow() } : result;
    }

    public async Task<Result<string>> HandleAsync(ReadDocumentTextQuery query, CancellationToken cancellationToken)
    {
        var content = await runner.OpenAsync(new DocumentSource(query.SourceKind, query.SourceId), cancellationToken);
        if (!content.IsSuccess)
        {
            return content.Error!;
        }

        var text = await reader.ReadAsync(content.Value, cancellationToken);
        if (text.IsEmpty)
        {
            return Error.Validation("document", text.Problem ?? (reader.IsAvailable
                ? "The document has no text that could be read."
                : "The document has no text that could be read without the text extraction server."));
        }

        var pages = new StringBuilder();
        for (var i = 0; i < text.Pages.Count && pages.Length < ReadDocumentTextQuery.MaxLength; i++)
        {
            pages.Append($"--- Page {i + 1} ---\n{text.Pages[i].Trim()}\n\n");
        }

        return pages.Length > ReadDocumentTextQuery.MaxLength ? pages.ToString(0, ReadDocumentTextQuery.MaxLength) + "\n[… cut off]" : pages.ToString().TrimEnd();
    }

    private Task<StoredExtraction?> FindAsync(DocumentSource source, string schemaKey, CancellationToken cancellationToken) =>
        db.Set<StoredExtraction>().SingleOrDefaultAsync(e => e.SourceKind == source.Kind && e.SourceId == source.Id && e.SchemaKey == schemaKey, cancellationToken);

    // an automatic schema proposes its fields again
    private static ExtractionSchema StoredSchema(StoredExtraction stored) =>
        string.Equals(stored.SchemaKey, "auto", StringComparison.OrdinalIgnoreCase) ? ExtractionSchema.Auto(stored.ReadSchema().Instructions) : stored.ReadSchema();
}
