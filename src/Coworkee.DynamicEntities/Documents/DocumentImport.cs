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
        db.RemoveRange(await db.Set<DynamicImportDocument>().Where(d => d.CreatedAt < stale).Take(100).ToListAsync(cancellationToken));

        var document = new DynamicImportDocument
        {
            TenantId = user.TenantId!.Value,
            UserId = userId,
            SchemaKey = set.Schema.Key,
            SchemaVersion = set.Schema.CurrentVersion,
            OwnerId = command.OwnerId,
            FileName = name,
            ContentType = string.IsNullOrWhiteSpace(command.ContentType) ? "application/octet-stream" : command.ContentType.Trim()[..Math.Min(command.ContentType.Trim().Length, DynamicImportDocument.ContentTypeLength)],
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
            .OrderBy(d => d.CreatedAt).ToListAsync(cancellationToken);
        return documents.Select(Dto).ToList();
    }

    public async Task<Result> HandleAsync(DiscardDynamicImportDocumentCommand command, CancellationToken cancellationToken)
    {
        var found = await SetAsync(command.Set, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error!;
        }

        var userId = user.UserId!.Value;
        if (await db.Set<DynamicImportDocument>().SingleOrDefaultAsync(d => d.Id == command.Id && d.UserId == userId && d.SchemaKey == found.Value.Schema.Key, cancellationToken) is not { } document)
        {
            return DocumentNotFound;
        }

        db.Remove(document);
        return Result.Success();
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
        if (request.FilesProperty is { } slot && !definition.Properties.Any(p => p.Type == DynamicPropertyType.Files && p.Name == slot))
        {
            return Error.Validation(nameof(request.FilesProperty), $"'{slot}' is no Files property of the schema.");
        }

        var plan = await PlanAsync(set, request.Documents, request.KeyProperties, request.Choices, cancellationToken);
        if (!plan.IsSuccess)
        {
            return plan.Error!;
        }

        var (created, updated, skipped) = (0, 0, 0);
        var saved = new List<Guid>();
        var failed = new List<DynamicImportFailureDto>();
        var attachments = services.GetRequiredService<IRecordAttachments>();
        foreach (var row in plan.Value.Rows)
        {
            var values = row.Existing is { } existing ? await ChangesAsync(set, existing, row.Values, request.Strategy, cancellationToken) : row.Values;
            if (values is null || values.Count == 0)
            {
                skipped++;
                continue;
            }

            // every row in its own scope: a failed row leaves nothing tracked behind for the next one
            await using var scope = services.CreateAsyncScope();
            var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();
            using var reason = ChangeReason.Begin($"{Reason}: {row.Document.FileName}");
            Result<Guid> result;
            if (row.Existing is { } id)
            {
                var changed = await dispatcher.SendAsync(new UpdateDynamicRecordCommand(set.Schema.Key, id, values) { Import = true }, cancellationToken);
                result = changed.IsSuccess ? id : changed.Error!;
            }
            else
            {
                result = await dispatcher.SendAsync(new CreateDynamicRecordCommand(set.Schema.Key, values, row.Document.OwnerId) { Import = true }, cancellationToken);
            }

            if (!result.IsSuccess)
            {
                failed.Add(new DynamicImportFailureDto(row.Document.Id, row.Index, ODataImportRegistration.Describe(result.Error!)));
                continue;
            }

            _ = row.Existing is null ? created++ : updated++;
            saved.Add(result.Value);
            if (request.FilesProperty is { } files && !row.Document.Attached.Contains(result.Value))
            {
                row.Document.Attached.Add(result.Value);
                var put = await attachments.PutAsync(set.Schema.EntitySet, result.Value, files, row.Document.FileName, row.Document.ContentType, new MemoryStream(row.Document.Content), cancellationToken);
                if (!put.IsSuccess)
                {
                    failed.Add(new DynamicImportFailureDto(row.Document.Id, row.Index, put.Error!.Message));
                }
            }

        }

        // a document whose rows were all saved (or skipped) is done; one with a failed row stays for another try
        var done = plan.Value.Documents.Where(d => d.Status == ExtractionStatus.Done && failed.All(f => f.DocumentId != d.Row.Id)).Select(d => d.Row).ToList();
        db.RemoveRange(done);
        return new DynamicImportResultDto(created, updated, skipped, saved, failed);
    }

    // ---- the plan of an import: rows from the extractions, values in the record's JSON form

    private sealed record PlannedDocument(DynamicImportDocument Row, ExtractionStatus? Status)
    {
        public HashSet<Guid> Attached { get; } = [];

        public string FileName => Row.FileName;

        public string ContentType => Row.ContentType;

        public byte[] Content => Row.Content;

        public Guid Id => Row.Id;

        public Guid? OwnerId => Row.OwnerId;
    }

    private sealed record PlannedRow(PlannedDocument Document, int Index, Dictionary<string, JsonElement> Values, List<DynamicProblemDto> Problems, Guid? Existing);

    private sealed record Plan(
        List<PlannedDocument> Documents, List<PlannedRow> Rows, Dictionary<(string Property, string List, string Text), int> Unmatched, List<DynamicImportDocumentStateDto> States);

    private async Task<Result<Plan>> PlanAsync(
        DynamicSetModel set, IReadOnlyList<Guid> ids, IReadOnlyList<string>? keyNames, IReadOnlyList<DynamicImportChoice>? choices, CancellationToken cancellationToken)
    {
        if (Extractions is not { } extractions)
        {
            return Unavailable;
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
        var wanted = ids.Distinct().Take(DynamicImportDocument.MostPerImport).ToList();
        var rows = await db.Set<DynamicImportDocument>().Where(d => wanted.Contains(d.Id) && d.UserId == userId && d.SchemaKey == set.Schema.Key).ToListAsync(cancellationToken);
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
            var extraction = await extractions.GetAsync(Source(row), DocumentImportSchema.Key(row.SchemaKey, row.SchemaVersion), cancellationToken: cancellationToken);
            var document = new PlannedDocument(row, extraction.IsSuccess ? extraction.Value.Status : null);
            plan.Documents.Add(document);
            plan.States.Add(new DynamicImportDocumentStateDto(row.Id, row.FileName, document.Status, extraction.IsSuccess ? extraction.Value.Error : extraction.Error!.Message));
            if (document.Status != ExtractionStatus.Done || extraction.Value.Current is not { ValueKind: JsonValueKind.Object } current
                || !current.TryGetProperty(DocumentImportSchema.RecordsField, out var entries) || entries.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            var index = 0;
            foreach (var entry in entries.EnumerateArray())
            {
                var planned = new PlannedRow(document, index++, new Dictionary<string, JsonElement>(StringComparer.Ordinal), [], null);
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

                var existing = keys.Count > 0 && keys.All(k => planned.Values.ContainsKey(k.Name)) ? await ExistingAsync(set, keys, planned.Values, cancellationToken) : null;
                plan.Rows.Add(planned with { Existing = existing });
            }
        }

        return plan;
    }

    // the values a row changes in an existing record; null: none
    private async Task<Dictionary<string, JsonElement>?> ChangesAsync(
        DynamicSetModel set, Guid id, Dictionary<string, JsonElement> extracted, DynamicDuplicateStrategy strategy, CancellationToken cancellationToken)
    {
        if (strategy == DynamicDuplicateStrategy.Skip || await records.FindAsync(set, id, tracked: false, cancellationToken) is not { } record)
        {
            return null;
        }

        var version = RecordHandlers.Version(set, record);
        var stored = ((IDynamicRecord)record).Values;
        HashSet<string> manual = [];
        if (strategy == DynamicDuplicateStrategy.KeepManual)
        {
            // what a person changed: the updates of the record not made by a document import
            var entityId = id.ToString();
            manual = [.. await db.Set<AuditEntry>().AsNoTracking()
                .Where(e => e.EntityType == set.ClrType.Name && e.EntityId == entityId && e.Action == AuditAction.Updated && (e.Reason == null || !e.Reason.StartsWith(Reason)))
                .SelectMany(e => e.Changes.Select(c => c.Property)).Distinct().ToListAsync(cancellationToken)];
        }

        var changes = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var (name, value) in extracted)
        {
            var property = name.EndsWith("Currency", StringComparison.Ordinal) && set.MemberOf(version, name) is null ? name[..^"Currency".Length] : name;
            var member = set.MemberOf(version, property);
            var keep = strategy switch
            {
                DynamicDuplicateStrategy.FillEmpty => stored.GetValueOrDefault(property) is not null,
                DynamicDuplicateStrategy.KeepManual => member is not null && manual.Contains(member),
                _ => false,
            };
            if (!keep)
            {
                changes[name] = value;
            }
        }

        return changes;
    }

    private async Task<Guid?> ExistingAsync(DynamicSetModel set, List<DynamicPropertyDefinition> keys, Dictionary<string, JsonElement> values, CancellationToken cancellationToken)
    {
        var version = set.Schema.CurrentVersion;
        var equal = new List<(string Member, object? Value)>();
        foreach (var key in keys)
        {
            if (set.MemberOf(version, key.Name) is not { } member)
            {
                return null;
            }

            equal.Add((member, RecordValues.Read(key, values[key.Name])));
        }

        return await (Task<Guid?>)typeof(DocumentImportHandlers).GetMethod(nameof(FindAsync), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
            .MakeGenericMethod(set.ClrType).Invoke(null, [services, equal, cancellationToken])!;
    }

    // the first record the user sees whose key members have the values; a text compares as it is stored
    private static async Task<Guid?> FindAsync<T>(IServiceProvider services, List<(string Member, object? Value)> equal, CancellationToken cancellationToken)
        where T : DynamicRecord
    {
        var row = Expression.Parameter(typeof(T), "r");
        Expression body = Expression.Constant(true);
        foreach (var (member, value) in equal)
        {
            var property = Expression.Property(row, member);
            body = Expression.AndAlso(body, Expression.Equal(property, Expression.Constant(value, property.Type)));
        }

        var visible = await ODataEntityAccess.VisibleAsync<T>(services, cancellationToken);
        return await visible.Where(Expression.Lambda<Func<T, bool>>(body, row)).OrderBy(r => r.CreatedAt).Select(r => (Guid?)r.Id).FirstOrDefaultAsync(cancellationToken);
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

    private static DynamicImportDocumentDto Dto(DynamicImportDocument d) =>
        new(d.Id, d.FileName, d.Content.LongLength, d.OwnerId, DocumentImportSources.ImportKind, d.Id.ToString(), DocumentImportSchema.Key(d.SchemaKey, d.SchemaVersion), d.CreatedAt);
}
