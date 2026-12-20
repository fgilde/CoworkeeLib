using System.Linq.Expressions;
using System.Text.Json;
using System.Text.Json.Nodes;
using Coworkee.Application.Authorization;
using Coworkee.Application.Events;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Contracts.Extraction;
using Coworkee.Core.Results;
using Coworkee.Core.Security;
using Coworkee.DynamicEntities.Api;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Records;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.Extraction;
using Coworkee.Files.Attachments;
using Coworkee.Infrastructure.Auditing;
using Coworkee.Infrastructure.Persistence;
using Coworkee.OData;
using Coworkee.OData.Transfer;
using Coworkee.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.DynamicEntities.Documents;

// No [RequiresPermission]: the permissions are those of the set (Create and Import), asked by the handler like the record commands do; the
// extraction asks Extraction.Run and Extraction.View itself.

/// <summary>Stores a document for the import of a set and starts its extraction (as the current user, through Coworkee.Extraction).</summary>
[NoPermissionRequired("The permission depends on the set: the handler asks for Create and Import of the schema.")]
[AiTool(Exclude = true)]
public sealed record UploadDynamicImportDocumentCommand(string Set, string FileName, string? ContentType, byte[] Content, Guid? OwnerId = null)
    : ICommand<Result<DynamicImportDocumentDto>>;

/// <summary>The uploaded documents of the current user for the set that are not saved yet.</summary>
[NoPermissionRequired("The permission depends on the set: the handler asks for Create and Import of the schema.")]
[AiTool(Exclude = true)]
public sealed record GetDynamicImportDocumentsQuery(string Set) : IQuery<Result<IReadOnlyList<DynamicImportDocumentDto>>>;

[NoPermissionRequired("The permission depends on the set: the handler asks for Create and Import of the schema.")]
[AiTool(Exclude = true)]
public sealed record DiscardDynamicImportDocumentCommand(string Set, Guid Id) : ICommand<Result>;

/// <summary>The records the extracted values would give, with the list values matched and the existing records found; nothing is saved.</summary>
[NoPermissionRequired("The permission depends on the set: the handler asks for Create and Import of the schema.")]
[AiTool(Exclude = true)]
public sealed record CheckDynamicImportQuery(string Set, DynamicImportCheckRequest Request) : IQuery<Result<DynamicImportCheckDto>>;

/// <summary>Saves the extracted records, each through the record commands in a scope of its own; the documents become files of their records.</summary>
[NoPermissionRequired("The permission depends on the set: the handler asks for Create and Import of the schema; each row asks Create or Edit again.")]
[AiTool(Exclude = true)]
public sealed record SaveDynamicImportCommand(string Set, DynamicImportSaveRequest Request) : ICommand<Result<DynamicImportResultDto>>;

/// <summary>
/// The import of records from documents: upload, the AI extraction of the properties marked "from documents" (several records per document),
/// the list values matched (label, alias, match key, similar text), existing records found by key properties and the duplicate strategies.
/// </summary>
internal sealed class DocumentImportHandlers(
    IServiceProvider services, CoworkeeDbContext db, DynamicRuntime runtime, RecordHandlers records, ICurrentUser user, TimeProvider clock)
    : IHandler<UploadDynamicImportDocumentCommand, Result<DynamicImportDocumentDto>>,
      IHandler<GetDynamicImportDocumentsQuery, Result<IReadOnlyList<DynamicImportDocumentDto>>>,
      IHandler<DiscardDynamicImportDocumentCommand, Result>,
      IHandler<CheckDynamicImportQuery, Result<DynamicImportCheckDto>>,
      IHandler<SaveDynamicImportCommand, Result<DynamicImportResultDto>>
{
    public const string UnavailableCode = "dynamic.import_unavailable";

    public const string InvalidValueCode = "dynamic.import_value";

    /// <summary>The reason of the audit entries of a saved row; the strategy "keep manual edits" leaves out what changed without it.</summary>
    public const string Reason = "Document import";

    private static readonly Error Unavailable = Error.Forbidden(UnavailableCode, "Importing from documents needs the extraction module and an AI model.");

    private static readonly Error DocumentNotFound = Error.NotFound("dynamic.import_document_not_found", "There is no such document.");

    private static readonly Microsoft.AspNetCore.StaticFiles.FileExtensionContentTypeProvider ContentTypes = new();

    // the most picked values one import sends
    private const int MostChoices = 500;

    private IDocumentExtractionService? Extractions => services.GetService<IDocumentExtractionService>();

    public async Task<Result<DynamicImportDocumentDto>> HandleAsync(UploadDynamicImportDocumentCommand command, CancellationToken cancellationToken)
    {
        var found = await SetAsync(command.Set, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error!;
        }

        var set = found.Value;
        if (Extractions is not { } extractions)
        {
            return Unavailable;
        }

        if (DocumentImportSchema.Properties(set.Definition(set.Schema.CurrentVersion)).Count == 0)
        {
            return Error.Validation(nameof(command.Set), "No property of the schema is marked to be found in documents.");
        }

        if (command.OwnerId is { } owner && !await OwnerVisibleAsync(set, owner, cancellationToken))
        {
            return RecordHandlers.RecordNotFound;
        }

        var name = Path.GetFileName(command.FileName ?? string.Empty).Trim();
        name = name.Length > DynamicImportDocument.FileNameLength ? name[^DynamicImportDocument.FileNameLength..] : name;
        if (name.Length == 0 || command.Content is not { Length: > 0 and <= DynamicImportDocument.MaxBytes })
        {
            return Error.Validation(nameof(command.Content), $"A document has a name and at most {DynamicImportDocument.MaxBytes / 1024 / 1024} MB.");
        }

        // the kinds a document reader of the import reads; the type follows the name, not what the browser sent (the record's file keeps it)
        var extension = Path.GetExtension(name).ToLowerInvariant();
        if (!OData.Transfer.Import.ImportFileReader.DocumentExtensions.Contains(extension) || !ContentTypes.TryGetContentType(name, out var contentType))
        {
            return Error.Validation(nameof(command.Content), $"Upload a document of the kinds {string.Join(", ", OData.Transfer.Import.ImportFileReader.DocumentExtensions)}.");
        }

        using (var scanned = new MemoryStream(command.Content, writable: false))
        {
            if ((await services.GetRequiredService<IVirusScanner>().ScanAsync(scanned, name, cancellationToken)).RefusalFor(name) is { } refusal)
            {
                return Error.Validation(nameof(command.Content), refusal);
            }
        }

        var userId = user.UserId!.Value;
        var waiting = await db.Set<DynamicImportDocument>().CountAsync(d => d.UserId == userId && d.SchemaKey == set.Schema.Key, cancellationToken);
        if (waiting >= DynamicImportDocument.MostPerImport * 2)
        {
            return Error.Validation(nameof(command.Content), "Save or discard the documents waiting for this import first.");
        }

        // ponytail: documents left behind go with the next upload of the tenant, no retention job; one when uploads are rare and documents large
        var stale = clock.GetUtcNow() - DynamicImportDocument.KeptFor;
        await db.Set<DynamicImportDocument>().Where(d => d.CreatedAt < stale).ExecuteDeleteAsync(cancellationToken);

        var document = new DynamicImportDocument
        {
            TenantId = user.TenantId!.Value,
            UserId = userId,
            SchemaKey = set.Schema.Key,
            SchemaVersion = set.Schema.CurrentVersion,
            OwnerId = command.OwnerId,
            FileName = name,
            ContentType = contentType,
            Size = command.Content.LongLength,
            Content = command.Content,
            CreatedAt = clock.GetUtcNow(),
        };
        // the extraction's command finds the row in this context (DocumentImportSources) and saves it with the queued extraction
        db.Add(document);
        var schema = await DocumentImportSchema.BuildAsync(db, set, document.SchemaVersion, cancellationToken);
        var started = await extractions.StartAsync(Source(document), schema, null, cancellationToken);
        return started.IsSuccess ? Dto(document) : started.Error!;
    }

    public async Task<Result<IReadOnlyList<DynamicImportDocumentDto>>> HandleAsync(GetDynamicImportDocumentsQuery query, CancellationToken cancellationToken)
    {
        var found = await SetAsync(query.Set, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error!;
        }

        var userId = user.UserId!.Value;
        var documents = await db.Set<DynamicImportDocument>().AsNoTracking().Where(d => d.UserId == userId && d.SchemaKey == found.Value.Schema.Key)
            .OrderBy(d => d.CreatedAt).Select(d => new { d.Id, d.FileName, d.Size, d.OwnerId, d.SchemaKey, d.SchemaVersion, d.CreatedAt }).ToListAsync(cancellationToken);
        return documents.Select(d => Dto(d.Id, d.FileName, d.Size, d.OwnerId, d.SchemaKey, d.SchemaVersion, d.CreatedAt)).ToList();
    }

    public async Task<Result> HandleAsync(DiscardDynamicImportDocumentCommand command, CancellationToken cancellationToken)
    {
        var found = await SetAsync(command.Set, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error!;
        }

        var userId = user.UserId!.Value;
        return await db.Set<DynamicImportDocument>().Where(d => d.Id == command.Id && d.UserId == userId && d.SchemaKey == found.Value.Schema.Key)
            .ExecuteDeleteAsync(cancellationToken) == 0 ? DocumentNotFound : Result.Success();
    }

    public async Task<Result<DynamicImportCheckDto>> HandleAsync(CheckDynamicImportQuery query, CancellationToken cancellationToken)
    {
        var found = await SetAsync(query.Set, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error!;
        }

        var plan = await PlanAsync(found.Value, query.Request.Documents, query.Request.KeyProperties, query.Request.Choices, cancellationToken);
        return plan.IsSuccess ? new DynamicImportCheckDto(
            [.. plan.Value.Rows.Select(r => new DynamicImportRowDto(r.Document.Id, r.Index, r.Values, r.Problems, r.Existing))],
            [.. plan.Value.Unmatched.Select(u => new DynamicUnmatchedValueDto(u.Key.Property, u.Key.List, u.Key.Text, u.Value))],
            plan.Value.States) : plan.Error!;
    }

    public async Task<Result<DynamicImportResultDto>> HandleAsync(SaveDynamicImportCommand command, CancellationToken cancellationToken)
    {
        var found = await SetAsync(command.Set, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error!;
        }

        var set = found.Value;
        var request = command.Request;
        var definition = set.Definition(set.Schema.CurrentVersion);
        if (request.FilesProperty is { } slot)
        {
            if (definition.Properties.FirstOrDefault(p => p.Type == DynamicPropertyType.Files && p.Name == slot) is not { } files)
            {
                return Error.Validation(nameof(request.FilesProperty), $"'{slot}' is no Files property of the schema.");
            }

            // the files of a property with a write permission change only for who holds it, as in the record's form and through the files endpoint
            if (files.WritePermission is { } permission && !await services.GetRequiredService<IPermissionChecker>().IsGrantedAsync(permission, cancellationToken))
            {
                return Error.Forbidden(RecordValidation.Forbidden, $"You may not change the files of '{slot}'.");
            }
        }

        var claim = await ClaimAsync(set, request.Documents, cancellationToken);
        if (!claim.IsSuccess)
        {
            return claim.Error!;
        }

        try
        {
            return await SaveAsync(set, request, claim.Value, cancellationToken);
        }
        finally
        {
            await ReleaseAsync(claim.Value);
        }
    }

    private async Task<Result<DynamicImportResultDto>> SaveAsync(DynamicSetModel set, DynamicImportSaveRequest request, Guid claim, CancellationToken cancellationToken)
    {
        var plan = await PlanAsync(set, request.Documents, request.KeyProperties, request.Choices, cancellationToken);
        if (!plan.IsSuccess)
        {
            return plan.Error!;
        }

        var (created, updated, skipped) = (0, 0, 0);
        var saved = new List<Guid>();
        var failed = new List<DynamicImportFailureDto>();
        foreach (var document in plan.Value.Documents.Where(d => d.Status != ExtractionStatus.Done))
        {
            // it stays for a save once it is read
            failed.Add(new DynamicImportFailureDto(document.Id, -1, "The document is not read yet."));
        }

        // rows of this save with the same key values are one record: the first creates it, the others change it
        var made = new Dictionary<string, Guid>(StringComparer.Ordinal);
        foreach (var row in plan.Value.Rows)
        {
            if (row.Document.Saved.Contains(row.Index))
            {
                // saved by an earlier save that did not end
                skipped++;
                continue;
            }

            if (row.Problems.Count > 0)
            {
                failed.Add(new DynamicImportFailureDto(row.Document.Id, row.Index, string.Join(" ", row.Problems.Select(p => p.Name is null ? p.Message : $"{p.Name}: {p.Message}"))));
                continue;
            }

            var existing = row.Existing ?? (row.Key is { } key && made.TryGetValue(key, out var earlier) ? earlier : null);
            var change = existing is { } stored ? await ChangesAsync(set, stored, row.Values, request.Strategy, cancellationToken) : null;
            if (existing is not null && change is not { Values.Count: > 0 })
            {
                skipped++;
                continue;
            }

            // every row in its own scope: a failed row leaves nothing tracked behind for the next one
            await using var scope = services.CreateAsyncScope();
            var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();
            using var reason = ChangeReason.Begin($"{Reason}: {row.Document.FileName}");
            Result<Guid> result;
            if (existing is { } id)
            {
                // the values were compared with the record as it is now: a change made meanwhile is a conflict, not overwritten
                var changed = await dispatcher.SendAsync(new UpdateDynamicRecordCommand(set.Schema.Key, id, change!.Values, change.Token) { Import = true }, cancellationToken);
                result = changed.IsSuccess ? id : changed.Error!;
            }
            else
            {
                result = await dispatcher.SendAsync(new CreateDynamicRecordCommand(set.Schema.Key, row.Values, row.Document.OwnerId) { Import = true }, cancellationToken);
            }

            if (!result.IsSuccess)
            {
                failed.Add(new DynamicImportFailureDto(row.Document.Id, row.Index, ODataImportRegistration.Describe(result.Error!)));
                continue;
            }

            if (existing is null && row.Key is { } madeKey)
            {
                made[madeKey] = result.Value;
            }

            _ = existing is null ? created++ : updated++;
            saved.Add(result.Value);
            if (request.FilesProperty is { } files
                && await AttachAsync(scope.ServiceProvider, set, result.Value, files, row.Document, existing is null || request.Strategy == DynamicDuplicateStrategy.Overwrite, cancellationToken) is { } problem)
            {
                failed.Add(new DynamicImportFailureDto(row.Document.Id, row.Index, problem));
            }

            // ponytail: written after the row's own commit; a host that dies between both saves the row again with the next save
            row.Document.Saved.Add(row.Index);
            var rows = JsonSerializer.Serialize(row.Document.Saved.Order());
            await BookAsync(documents => documents.Where(d => d.Id == row.Document.Id).ExecuteUpdateAsync(s => s.SetProperty(d => d.SavedRows, rows), CancellationToken.None));
            // the claim lasts while rows are saved: a long save is no free document for a second request
            var now = clock.GetUtcNow();
            await BookAsync(documents => documents.Where(d => d.Claim == claim).ExecuteUpdateAsync(s => s.SetProperty(d => d.ClaimedAt, now), CancellationToken.None));
        }

        // a document whose rows were all saved (or skipped) is done; one with a failed row stays for another try
        var done = plan.Value.Documents.Where(d => d.Status == ExtractionStatus.Done && failed.All(f => f.DocumentId != d.Id)).Select(d => d.Id).ToList();
        await BookAsync(documents => documents.Where(d => done.Contains(d.Id)).ExecuteDeleteAsync(CancellationToken.None));
        return new DynamicImportResultDto(created, updated, skipped, saved, failed);
    }

    // the document goes to the record once: to a new record or one the import overwrites, else only into an empty slot; the same file (name and
    // size) is never added a second time
    private async Task<string?> AttachAsync(IServiceProvider scope, DynamicSetModel set, Guid id, string slot, PlannedDocument document, bool writes, CancellationToken cancellationToken)
    {
        var attachments = scope.GetRequiredService<IRecordAttachments>();
        var there = await attachments.ListAsync(set.Schema.EntitySet, id, slot, cancellationToken);
        if ((!writes && there.Count > 0) || there.Any(a => a.FileName == document.FileName && a.Size == document.Size))
        {
            return null;
        }

        document.Content ??= await db.Set<DynamicImportDocument>().Where(d => d.Id == document.Id).Select(d => d.Content).SingleAsync(cancellationToken);
        var put = await attachments.PutAsync(set.Schema.EntitySet, id, slot, document.FileName, document.ContentType, new MemoryStream(document.Content), cancellationToken);
        if (!put.IsSuccess)
        {
            return put.Error!.Message;
        }

        await scope.GetRequiredService<Application.IUnitOfWork>().SaveChangesAsync(cancellationToken);
        return null;
    }

    /// <summary>
    /// Marks the documents as saved by this request, outside its transaction; a second save of them (a double click, a retry while the first
    /// runs) is refused until the first is done or <see cref="DynamicImportDocument.ClaimedFor"/> passed.
    /// </summary>
    private async Task<Result<Guid>> ClaimAsync(DynamicSetModel set, IReadOnlyList<Guid> ids, CancellationToken cancellationToken)
    {
        var wanted = ids.Distinct().ToList();
        if (wanted.Count is 0 or > DynamicImportDocument.MostPerImport)
        {
            return Error.Validation(nameof(DynamicImportSaveRequest.Documents), $"Save 1 to {DynamicImportDocument.MostPerImport} documents at once.");
        }

        var (claim, now, userId, key) = (Guid.NewGuid(), clock.GetUtcNow(), user.UserId!.Value, set.Schema.Key);
        var free = now - DynamicImportDocument.ClaimedFor;
        var claimed = await BookAsync(documents => documents.Where(d => wanted.Contains(d.Id) && d.UserId == userId && d.SchemaKey == key && (d.Claim == null || d.ClaimedAt < free))
            .ExecuteUpdateAsync(s => s.SetProperty(d => d.Claim, claim).SetProperty(d => d.ClaimedAt, now), cancellationToken));
        if (claimed == wanted.Count)
        {
            return claim;
        }

        await ReleaseAsync(claim);
        var there = await BookAsync(documents => documents.CountAsync(d => wanted.Contains(d.Id) && d.UserId == userId && d.SchemaKey == key, cancellationToken));
        return there == wanted.Count ? Error.Conflict("dynamic.import_busy", "These documents are being saved already.") : DocumentNotFound;
    }

    private Task ReleaseAsync(Guid claim) =>
        BookAsync(documents => documents.Where(d => d.Claim == claim)
            .ExecuteUpdateAsync(s => s.SetProperty(d => d.Claim, (Guid?)null).SetProperty(d => d.ClaimedAt, (DateTimeOffset?)null), CancellationToken.None));

    // the bookkeeping of the documents in a context of its own: it holds, whatever happens to the transaction of the request
    private async Task<T> BookAsync<T>(Func<IQueryable<DynamicImportDocument>, Task<T>> work)
    {
        await using var scope = services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>().Set<DynamicImportDocument>());
    }

    // ---- the plan of an import: rows from the extractions, values in the record's JSON form

    private sealed record PlannedDocument(Guid Id, string FileName, string ContentType, long Size, Guid? OwnerId, HashSet<int> Saved, ExtractionStatus? Status)
    {
        /// <summary>Read when the first record gets the document.</summary>
        public byte[]? Content { get; set; }
    }

    private sealed record PlannedRow(PlannedDocument Document, int Index, Dictionary<string, JsonElement> Values, List<DynamicProblemDto> Problems, Guid? Existing, string? Key);

    private sealed record Plan(
        List<PlannedDocument> Documents, List<PlannedRow> Rows, Dictionary<(string Property, string List, string Text), int> Unmatched, List<DynamicImportDocumentStateDto> States);

    private sealed record Change(Dictionary<string, JsonElement> Values, uint Token);

    private async Task<Result<Plan>> PlanAsync(
        DynamicSetModel set, IReadOnlyList<Guid> ids, IReadOnlyList<string>? keyNames, IReadOnlyList<DynamicImportChoice>? choices, CancellationToken cancellationToken)
    {
        if (Extractions is not { } extractions)
        {
            return Unavailable;
        }

        if (ids.Count > DynamicImportDocument.MostPerImport || choices?.Count > MostChoices)
        {
            return Error.Validation(nameof(DynamicImportCheckRequest.Documents), $"An import takes at most {DynamicImportDocument.MostPerImport} documents and {MostChoices} choices.");
        }

        var definition = set.Definition(set.Schema.CurrentVersion);
        var keys = new List<DynamicPropertyDefinition>();
        foreach (var name in keyNames ?? [])
        {
            if (definition.Properties.FirstOrDefault(p => p.Name == name) is not { } key || !DocumentImportSchema.Extracts(key))
            {
                return Error.Validation(nameof(DynamicImportCheckRequest.KeyProperties), $"'{name}' is no property the import reads from documents.");
            }

            keys.Add(key);
        }

        var userId = user.UserId!.Value;
        var wanted = ids.Distinct().ToList();
        var rows = await db.Set<DynamicImportDocument>().AsNoTracking().Where(d => wanted.Contains(d.Id) && d.UserId == userId && d.SchemaKey == set.Schema.Key)
            .Select(d => new { d.Id, d.FileName, d.ContentType, d.Size, d.OwnerId, d.SavedRows, d.SchemaKey, d.SchemaVersion, d.CreatedAt }).ToListAsync(cancellationToken);
        if (rows.Count != wanted.Count || ids.Count == 0)
        {
            return DocumentNotFound;
        }

        var properties = DocumentImportSchema.Properties(definition);
        var lists = await DocumentImportSchema.CandidatesAsync(db, properties, cancellationToken);
        var picked = (choices ?? []).GroupBy(c => (c.Property, ValueMatcher.Normalize(c.Text))).ToDictionary(g => g.Key, g => g.Last().ValueId);
        var plan = new Plan([], [], [], []);
        foreach (var row in rows.OrderBy(r => r.CreatedAt))
        {
            var extraction = await extractions.GetAsync(new DocumentSource(DocumentImportSources.ImportKind, row.Id.ToString()), DocumentImportSchema.Key(row.SchemaKey, row.SchemaVersion), cancellationToken: cancellationToken);
            var document = new PlannedDocument(row.Id, row.FileName, row.ContentType, row.Size, row.OwnerId,
                [.. JsonSerializer.Deserialize<List<int>>(row.SavedRows ?? "[]") ?? []], extraction.IsSuccess ? extraction.Value.Status : null);
            plan.Documents.Add(document);
            // a version published since the upload has properties the extraction did not read
            var note = row.SchemaVersion != set.Schema.CurrentVersion ? $"Read with version {row.SchemaVersion} of the schema; it is at version {set.Schema.CurrentVersion} now." : null;
            plan.States.Add(new DynamicImportDocumentStateDto(row.Id, row.FileName, document.Status, extraction.IsSuccess ? extraction.Value.Error ?? note : extraction.Error!.Message));
            if (document.Status != ExtractionStatus.Done || extraction.Value.Current is not { ValueKind: JsonValueKind.Object } current
                || !current.TryGetProperty(DocumentImportSchema.RecordsField, out var entries) || entries.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            var index = 0;
            foreach (var entry in entries.EnumerateArray())
            {
                var planned = new PlannedRow(document, index++, new Dictionary<string, JsonElement>(StringComparer.Ordinal), [], null, null);
                foreach (var property in properties)
                {
                    if (entry.ValueKind != JsonValueKind.Object || !entry.TryGetProperty(property.Name, out var value) || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
                    {
                        continue;
                    }

                    if (property.Type == DynamicPropertyType.ValueList)
                    {
                        var text = value.ValueKind == JsonValueKind.String ? value.GetString() : value.GetRawText();
                        var id = picked.TryGetValue((property.Name, ValueMatcher.Normalize(text)), out var chosen) ? chosen : ValueMatcher.Match(text, lists[property.ValueList!]);
                        if (id is { } matched)
                        {
                            planned.Values[property.Name] = RecordValues.Write(matched);
                        }
                        else if (!string.IsNullOrWhiteSpace(text))
                        {
                            var unmatched = (property.Name, property.ValueList!, text.Trim());
                            plan.Unmatched[unmatched] = plan.Unmatched.GetValueOrDefault(unmatched) + 1;
                        }

                        continue;
                    }

                    try
                    {
                        _ = RecordValues.Read(property, value);
                        planned.Values[property.Name] = value;
                    }
                    catch (FormatException e)
                    {
                        planned.Problems.Add(new DynamicProblemDto(InvalidValueCode, e.Message, property.Name));
                    }

                    if (property.Type == DynamicPropertyType.Money && entry.TryGetProperty(DocumentImportSchema.CurrencyField(property), out var currency) && currency.ValueKind == JsonValueKind.String)
                    {
                        planned.Values[property.Name + "Currency"] = currency;
                    }
                }

                if (keys.Count == 0 || !keys.All(k => planned.Values.ContainsKey(k.Name)))
                {
                    plan.Rows.Add(planned);
                    continue;
                }

                var (existing, several) = await ExistingAsync(set, keys, planned.Values, cancellationToken);
                if (several)
                {
                    planned.Problems.Add(new DynamicProblemDto(InvalidValueCode, "More than one record has these key values.", null));
                }

                plan.Rows.Add(planned with { Existing = existing, Key = KeyOf(keys, planned.Values) });
            }
        }

        return plan;
    }

    // the key values of a row as one text, compared like the stored keys: texts trimmed and without regard to case
    private static string KeyOf(List<DynamicPropertyDefinition> keys, Dictionary<string, JsonElement> values) =>
        string.Join('\u001f', keys.Select(k => RecordValues.Read(k, values[k.Name]) is string text ? text.Trim().ToUpperInvariant() : values[k.Name].GetRawText()));

    // the values a row changes in an existing record, with the version they were compared with; null: none
    private async Task<Change?> ChangesAsync(
        DynamicSetModel set, Guid id, Dictionary<string, JsonElement> extracted, DynamicDuplicateStrategy strategy, CancellationToken cancellationToken)
    {
        if (strategy == DynamicDuplicateStrategy.Skip || await records.FindAsync(set, id, tracked: false, cancellationToken) is not { } record)
        {
            return null;
        }

        var version = RecordHandlers.Version(set, record);
        var stored = ((IDynamicRecord)record).Values;
        HashSet<string>? manual = [];
        if (strategy == DynamicDuplicateStrategy.KeepManual)
        {
            // what a person wrote: the values given at the creation and the changes, both when not made by a document import; with no trail at all
            // (auditing off, entries removed) every value counts as written by hand
            var entityId = id.ToString();
            var trail = db.Set<AuditEntry>().AsNoTracking().Where(e => e.EntityType == set.ClrType.Name && e.EntityId == entityId);
            // the changes are picked in memory: the filter on the entry's action inside its changes needs APPLY, which SQLite does not have
            var written = !await trail.AnyAsync(cancellationToken) ? null : await trail
                .Where(e => (e.Action == AuditAction.Updated || e.Action == AuditAction.Created) && (e.Reason == null || !e.Reason.StartsWith(Reason)))
                .Select(e => new { e.Action, e.Changes }).ToListAsync(cancellationToken);
            manual = written is null ? null
                : [.. written.SelectMany(e => e.Changes.Where(c => e.Action == AuditAction.Updated || c.NewValue != null).Select(c => c.Property))];
        }

        var changes = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var (name, value) in extracted)
        {
            var property = name.EndsWith("Currency", StringComparison.Ordinal) && set.MemberOf(version, name) is null ? name[..^"Currency".Length] : name;
            var member = set.MemberOf(version, property);
            var keep = strategy switch
            {
                DynamicDuplicateStrategy.FillEmpty => stored.GetValueOrDefault(property) is not (null or ""),
                DynamicDuplicateStrategy.KeepManual => manual is null || (member is not null && manual.Contains(member)),
                _ => false,
            };
            if (!keep)
            {
                changes[name] = value;
            }
        }

        return new Change(changes, record.Version);
    }

    private async Task<(Guid? Id, bool Several)> ExistingAsync(DynamicSetModel set, List<DynamicPropertyDefinition> keys, Dictionary<string, JsonElement> values, CancellationToken cancellationToken)
    {
        var version = set.Schema.CurrentVersion;
        var equal = new List<(string Member, object? Value)>();
        foreach (var key in keys)
        {
            if (set.MemberOf(version, key.Name) is not { } member)
            {
                return (null, false);
            }

            equal.Add((member, RecordValues.Read(key, values[key.Name])));
        }

        var found = await (Task<List<Guid>>)typeof(DocumentImportHandlers).GetMethod(nameof(FindAsync), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
            .MakeGenericMethod(set.ClrType).Invoke(null, [services, equal, cancellationToken])!;
        return (found.FirstOrDefault() is var id && id != Guid.Empty ? id : null, found.Count > 1);
    }

    // the first two records the user sees whose key members have the values; a text compares trimmed and without regard to case
    private static async Task<List<Guid>> FindAsync<T>(IServiceProvider services, List<(string Member, object? Value)> equal, CancellationToken cancellationToken)
        where T : DynamicRecord
    {
        var row = Expression.Parameter(typeof(T), "r");
        Expression body = Expression.Constant(true);
        var lower = typeof(string).GetMethod(nameof(string.ToLower), Type.EmptyTypes)!;
        foreach (var (member, value) in equal)
        {
            Expression property = Expression.Property(row, member);
            body = Expression.AndAlso(body, value is string text
                ? Expression.Equal(Expression.Call(property, lower), Expression.Constant(text.Trim().ToLowerInvariant()))
                : Expression.Equal(property, Expression.Constant(value, property.Type)));
        }

        var visible = await ODataEntityAccess.VisibleAsync<T>(services, cancellationToken);
        return await visible.Where(Expression.Lambda<Func<T, bool>>(body, row)).OrderBy(r => r.CreatedAt).Select(r => r.Id).Take(2).ToListAsync(cancellationToken);
    }

    private async Task<bool> OwnerVisibleAsync(DynamicSetModel set, Guid owner, CancellationToken cancellationToken) =>
        OwnerRules.Belongs(set.Definition(set.Schema.CurrentVersion)) is { Reference.Target: { } target } && runtime.Current.ByKey(target) is { } owners
        && await records.FindAsync(owners, owner, tracked: false, cancellationToken) is not null;

    /// <summary>The set when the user may create records in it and import them (as the import of files asks).</summary>
    private Task<Result<DynamicSetModel>> SetAsync(string name, CancellationToken cancellationToken) =>
        user.UserId is null || user.TenantId is null
            ? Task.FromResult<Result<DynamicSetModel>>(Error.Forbidden("auth.forbidden", "Importing needs a user of a tenant."))
            : records.SetAsync(name, DynamicEntitiesPermissions.Create, import: true, cancellationToken);

    internal static DocumentSource Source(DynamicImportDocument document) => new(DocumentImportSources.ImportKind, document.Id.ToString());

    private static DynamicImportDocumentDto Dto(DynamicImportDocument d) => Dto(d.Id, d.FileName, d.Size, d.OwnerId, d.SchemaKey, d.SchemaVersion, d.CreatedAt);

    private static DynamicImportDocumentDto Dto(Guid id, string fileName, long size, Guid? ownerId, string schemaKey, int schemaVersion, DateTimeOffset createdAt) =>
        new(id, fileName, size, ownerId, DocumentImportSources.ImportKind, id.ToString(), DocumentImportSchema.Key(schemaKey, schemaVersion), createdAt);
}
