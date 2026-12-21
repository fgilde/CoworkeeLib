using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Coworkee.Application.Ai;
using Coworkee.Application.Authorization;
using Coworkee.Contracts.Data;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Contracts.Localization;
using Coworkee.Core.Results;
using Coworkee.DynamicEntities.Domain;
using Coworkee.Infrastructure.Persistence;
using Coworkee.OData;
using Coworkee.OData.Mapping;
using Coworkee.OData.Transfer.Import;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.DynamicEntities.Mappings;

/// <summary>
/// The mappings of the installation and what they do: managed with <see cref="DynamicEntitiesPermissions.Mappings.Manage"/>; viewing records "as" the
/// target needs read on the source, a transfer also the import of the target (its commands' permissions), and runs as an import job (progress, undo).
/// </summary>
public sealed class DynamicMappings(
    CoworkeeDbContext db, IServiceProvider services, ODataEntityRegistry registry, MappingEvaluator evaluator, IPermissionChecker permissions, ImportService imports,
    Runtime.DynamicRuntime runtime)
{
    /// <summary>Records a preview shows without a choice.</summary>
    public const int PreviewRecords = 5;

    /// <summary>The most records one view shows.</summary>
    public const int MostViewed = 200;

    /// <summary>The most records one transfer takes.</summary>
    public const int MostTransferred = 1000;

    private static readonly Error Forbidden = Error.Forbidden("auth.forbidden", $"Permission '{DynamicEntitiesPermissions.Mappings.Manage}' is required.");

    private static readonly Error NotFound = Error.NotFound("dynamic.mapping_not_found", "There is no such mapping.");

    private static readonly Error Changed = Error.Conflict("concurrency.conflict", "It was changed by someone else meanwhile. Load it again.");

    private Task<bool> ManagesAsync(CancellationToken cancellationToken) => permissions.IsGrantedAsync(DynamicEntitiesPermissions.Mappings.Manage, cancellationToken);

    /// <summary>The mappings whose source the user may read (of <paramref name="sourceSet"/> only, if given); the rules only for who manages them.</summary>
    public async Task<IReadOnlyList<DynamicMappingDto>> ListAsync(string? sourceSet, CancellationToken cancellationToken)
    {
        var manages = await ManagesAsync(cancellationToken);
        var query = db.Set<DynamicMapping>().AsNoTracking();
        if (sourceSet is not null)
        {
            var name = registry.Find(sourceSet)?.EntitySet ?? sourceSet;
            query = query.Where(m => m.SourceSet == name);
        }

        var found = new List<DynamicMappingDto>();
        HashSet<string>? targets = null;
        foreach (var mapping in await query.OrderBy(m => m.Title).ToListAsync(cancellationToken))
        {
            if (manages || (registry.Find(mapping.SourceSet) is { } set && await ODataEntityAccess.IsGrantedAsync(services, set.EntityType, cancellationToken)))
            {
                targets ??= (await imports.TargetsAsync(cancellationToken)).Select(t => t.EntitySet).ToHashSet(StringComparer.OrdinalIgnoreCase);
                found.Add(Dto(mapping, manages) with { CanTransfer = targets.Contains(mapping.TargetSet) });
            }
        }

        return found;
    }

    public async Task<Result<DynamicMappingDto>> GetAsync(Guid id, CancellationToken cancellationToken) =>
        !await ManagesAsync(cancellationToken) ? Forbidden
        : await db.Set<DynamicMapping>().AsNoTracking().SingleOrDefaultAsync(m => m.Id == id, cancellationToken) is { } mapping ? Dto(mapping, true)
        : NotFound;

    /// <param name="id">Null: a new mapping.</param>
    public async Task<Result<DynamicMappingDto>> SaveAsync(Guid? id, DynamicMappingRequest request, uint? concurrencyToken, CancellationToken cancellationToken)
    {
        if (!await ManagesAsync(cancellationToken))
        {
            return Forbidden;
        }

        var checkedRequest = await CheckAsync(request, cancellationToken);
        if (!checkedRequest.IsSuccess)
        {
            return checkedRequest.Error!;
        }

        DynamicMapping mapping;
        if (id is null)
        {
            mapping = new DynamicMapping { Title = string.Empty, SourceSet = string.Empty, TargetSet = string.Empty };
            db.Add(mapping);
        }
        else if (await db.Set<DynamicMapping>().SingleOrDefaultAsync(m => m.Id == id, cancellationToken) is { } stored)
        {
            if (concurrencyToken is { } token && token != stored.Version)
            {
                return Changed;
            }

            mapping = stored;
        }
        else
        {
            return NotFound;
        }

        (mapping.Title, mapping.SourceSet, mapping.TargetSet) = (request.Title.Trim(), checkedRequest.Value.Source, checkedRequest.Value.Target);
        mapping.Rules = JsonSerializer.Serialize(request.Rules.Select(r => new MappingRule(r.Target, r.Formula.Trim())), JsonSerializerOptions.Web);
        mapping.KeyTarget = request.KeyTarget;
        // the answer carries the token the row has once stored (PostgreSQL gives it on the save)
        await db.SaveChangesAsync(cancellationToken);
        return Dto(mapping, true);
    }

    public async Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!await ManagesAsync(cancellationToken))
        {
            return Forbidden;
        }

        if (await db.Set<DynamicMapping>().SingleOrDefaultAsync(m => m.Id == id, cancellationToken) is not { } mapping)
        {
            return NotFound;
        }

        db.Remove(mapping);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    /// <summary>What the editor offers for a pair of sets.</summary>
    public async Task<Result<DynamicMappingFieldsDto>> FieldsAsync(string sourceSet, string targetSet, CancellationToken cancellationToken)
    {
        if (!await ManagesAsync(cancellationToken))
        {
            return Forbidden;
        }

        var source = await evaluator.ReadableAsync(sourceSet, cancellationToken);
        if (!source.IsSuccess)
        {
            return source.Error!;
        }

        var target = await TargetFieldsAsync(targetSet, cancellationToken);
        var fields = await evaluator.FieldsAsync(sourceSet, cancellationToken);
        return target.IsSuccess
            ? new DynamicMappingFieldsDto([.. source.Value.Order(StringComparer.OrdinalIgnoreCase)], [.. target.Value.Select(f => f.ToDto())], fields.IsSuccess ? fields.Value : null)
            : target.Error!;
    }

    /// <summary>Unsaved rules on records of the source: the chosen ones, else the first few.</summary>
    public async Task<Result<IReadOnlyList<DynamicMappedRecordDto>>> PreviewAsync(DynamicMappingPreviewRequest request, CancellationToken cancellationToken)
    {
        if (!await ManagesAsync(cancellationToken))
        {
            return Forbidden;
        }

        if (request.Rules.Count > MappingEvaluator.MostRules)
        {
            return Error.Validation(nameof(request.Rules), $"A mapping has at most {MappingEvaluator.MostRules} rules.");
        }

        return await MapAsync(request.SourceSet, request.Rules, request.Ids, request.Ids is { Count: > 0 } ? MostViewed : PreviewRecords, cancellationToken);
    }

    /// <summary>Records of the mapping's source as the target would get them, read-only: nothing is written.</summary>
    public async Task<Result<DynamicMappingViewDto>> ViewAsync(Guid id, IReadOnlyList<Guid>? ids, CancellationToken cancellationToken)
    {
        if (await db.Set<DynamicMapping>().AsNoTracking().SingleOrDefaultAsync(m => m.Id == id, cancellationToken) is not { } mapping)
        {
            return NotFound;
        }

        var rules = Rules(mapping);
        var records = await MapAsync(mapping.SourceSet, rules, ids, MostViewed, cancellationToken);
        if (!records.IsSuccess)
        {
            return records.Error!;
        }

        var fields = registry.FindImport(mapping.TargetSet) is { } import ? await ImportField.OfAsync(services, import, registry, cancellationToken) : [];
        var columns = rules.Select(r => fields.FirstOrDefault(f => f.Name == r.Target)?.ToDto() ?? new ImportFieldDto(r.Target, r.Target, "String", false)).ToList();
        return new DynamicMappingViewDto(columns, records.Value);
    }

    /// <summary>
    /// Creates a record of the target per record of the source (the chosen ones, else every one the user sees, at most <see cref="MostTransferred"/>)
    /// through the import of the target: a job with progress, failures as a file, undo. Refused while a rule fails on a record. With a
    /// <see cref="DynamicMapping.KeyTarget"/> the import updates the record of the target with the same key value instead (upsert).
    /// </summary>
    public async Task<Result<DataTransferJobDto>> TransferAsync(Guid id, IReadOnlyList<Guid>? ids, CancellationToken cancellationToken)
    {
        if (await db.Set<DynamicMapping>().AsNoTracking().SingleOrDefaultAsync(m => m.Id == id, cancellationToken) is not { } mapping)
        {
            return NotFound;
        }

        if (!(await imports.TargetsAsync(cancellationToken)).Any(t => t.EntitySet.Equals(mapping.TargetSet, StringComparison.OrdinalIgnoreCase)))
        {
            return Error.Forbidden("import.forbidden", $"You may not import {mapping.TargetSet}.");
        }

        // writes go only to records someone chose; the whole set is no default
        if (ids is not { Count: > 0 })
        {
            return Error.Validation(nameof(ids), "Select the records to transfer.");
        }

        if (ids.Count > MostTransferred)
        {
            return Error.Validation(nameof(ids), $"A transfer takes at most {MostTransferred} records.");
        }

        var rules = Rules(mapping);
        var records = await MapAsync(mapping.SourceSet, rules, ids, MostTransferred + 1, cancellationToken);
        if (!records.IsSuccess)
        {
            return records.Error!;
        }

        if (records.Value.Count > MostTransferred)
        {
            return Error.Validation(nameof(ids), $"A transfer takes at most {MostTransferred} records: choose the records.");
        }

        if (records.Value.Count == 0)
        {
            return Error.Validation(nameof(ids), "There are no records to transfer.");
        }

        if (records.Value.Where(r => r.Errors.Count > 0).Take(3).ToList() is { Count: > 0 } failing)
        {
            return Error.Validation(nameof(mapping.Rules), "The rules fail on some records: "
                + string.Join("; ", failing.Select(r => string.Join(", ", r.Errors.Select(e => $"{e.Key}: {e.Value}")))));
        }

        var rows = new JsonArray([.. records.Value.Select(r => (JsonNode?)new JsonObject(rules.Select(rule => KeyValuePair.Create(rule.Target, Json(r.Values.GetValueOrDefault(rule.Target))))))]);
        var file = string.Concat(mapping.Title.Split(Path.GetInvalidFileNameChars())) is { Length: > 0 } name ? $"{name}.json" : "transfer.json";
        var sheet = await imports.UploadAsync(mapping.TargetSet, file, JsonSerializer.SerializeToUtf8Bytes(rows), cancellationToken);
        if (!sheet.IsSuccess)
        {
            return sheet.Error!;
        }

        // with a key, a record transferred before is updated: a second transfer of the same records creates no duplicates
        return await imports.StartAsync(sheet.Value.JobId, mapping.KeyTarget is { } key
            ? new ImportSettings([.. sheet.Value.Columns.Select(c => (string?)c.Header)], ImportMode.Upsert, key)
            : new ImportSettings([.. sheet.Value.Columns.Select(c => (string?)c.Header)]), cancellationToken);
    }

    /// <summary>Rules the AI proposes for the targets without one; it sees names, labels and types, nothing of the records. Wrong formulas are left out.</summary>
    public async Task<Result<IReadOnlyList<MappingRule>>> SuggestAsync(DynamicMappingSuggestRequest request, CancellationToken cancellationToken)
    {
        if (!await ManagesAsync(cancellationToken))
        {
            return Forbidden;
        }

        if (services.GetService<IAiStructuredGenerator>() is not { } ai || !await ai.IsAvailableAsync(cancellationToken))
        {
            return Error.Conflict("ai.unavailable", "No AI is set up.");
        }

        var readable = await evaluator.ReadableAsync(request.SourceSet, cancellationToken);
        var target = await TargetFieldsAsync(request.TargetSet, cancellationToken);
        if (!readable.IsSuccess || !target.IsSuccess)
        {
            return (readable.Error ?? target.Error)!;
        }

        var given = (request.Rules ?? []).Select(r => r.Target).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var open = target.Value.Where(f => !given.Contains(f.Name)).ToList();
        if (open.Count == 0)
        {
            return Array.Empty<MappingRule>();
        }

        var input = JsonSerializer.Serialize(new
        {
            source = new { set = request.SourceSet, names = readable.Value.Order(StringComparer.OrdinalIgnoreCase) },
            target = new { set = request.TargetSet, fields = open.Select(f => new { name = f.Name, label = f.Label, type = f.ToDto().Type, required = f.Required }) },
        }, JsonSerializerOptions.Web);
        var answer = await ai.GenerateAsync(new AiStructuredRequest(Instructions, input, SuggestSchema, "mapping"), cancellationToken);
        if (!answer.IsSuccess)
        {
            return answer.Error!;
        }

        var rules = answer.Value.Value.TryGetProperty("rules", out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray().Select(Rule).OfType<MappingRule>()
            : [];
        return rules.Where(r => open.Any(f => f.Name.Equals(r.Target, StringComparison.Ordinal)) && MappingEvaluator.Problem(r, readable.Value) is null)
            .DistinctBy(r => r.Target).ToList();
    }

    private const string Instructions =
        "You map records of a source set to a target set. For each target field you can fill from the source, give a formula. Formulas read source "
        + "values as {Name} (only the names listed; {Name.Other} follows a reference) and may compute with + - * /, & (joins texts), comparisons and "
        + "if(cond, a, b), coalesce(a, b), min, max, abs, round(x, n), floor, ceiling, len, upper, lower, text(x), today(), date(y, m, d), year, month, "
        + "day, addDays(date, n), addMonths(date, n), days(from, to), months(from, to); texts are written in single quotes. Leave out fields the "
        + "source cannot fill; never invent names.";

    private static readonly JsonElement SuggestSchema = JsonDocument.Parse("""
        {"type":"object","properties":{"rules":{"type":"array","items":{"type":"object","properties":{"target":{"type":"string"},"formula":{"type":"string"}},
        "required":["target","formula"],"additionalProperties":false}}},"required":["rules"],"additionalProperties":false}
        """).RootElement.Clone();

    private static MappingRule? Rule(JsonElement item) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty("target", out var target) && target.ValueKind == JsonValueKind.String
        && item.TryGetProperty("formula", out var formula) && formula.ValueKind == JsonValueKind.String
            ? new MappingRule(target.GetString()!, formula.GetString()!)
            : null;

    private sealed record Checked(string Source, string Target);

    private async Task<Result<Checked>> CheckAsync(DynamicMappingRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Trim().Length > DynamicMapping.TitleLength)
        {
            return Error.Validation(nameof(request.Title), $"Give the mapping a title of at most {DynamicMapping.TitleLength} characters.");
        }

        if (registry.Find(request.SourceSet) is not { } source || source.EntityType.GetProperty("Id")?.PropertyType != typeof(Guid))
        {
            return Error.Validation(nameof(request.SourceSet), $"There is no set '{request.SourceSet}' with records to map.");
        }

        var target = await TargetFieldsAsync(request.TargetSet, cancellationToken);
        if (!target.IsSuccess)
        {
            return Error.Validation(nameof(request.TargetSet), target.Error!.Message);
        }

        if (request.Rules is not { Count: > 0 and <= MappingEvaluator.MostRules })
        {
            return Error.Validation(nameof(request.Rules), $"A mapping has 1 to {MappingEvaluator.MostRules} rules.");
        }

        var readable = await evaluator.ReadableAsync(source.EntitySet, cancellationToken);
        var names = target.Value.Select(f => f.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var rule in request.Rules)
        {
            if (!names.Contains(rule.Target ?? string.Empty))
            {
                return Error.Validation(nameof(request.Rules), $"'{rule.Target}' is no field of {request.TargetSet}.");
            }

            if (MappingEvaluator.Problem(rule, readable.IsSuccess ? readable.Value : null) is { } problem)
            {
                return Error.Validation(nameof(request.Rules), $"{rule.Target}: {problem}");
            }
        }

        if (request.Rules.GroupBy(r => r.Target).FirstOrDefault(g => g.Count() > 1) is { } twice)
        {
            return Error.Validation(nameof(request.Rules), $"'{twice.Key}' has more than one rule.");
        }

        if (request.KeyTarget is { } key && !request.Rules.Any(r => r.Target == key))
        {
            return Error.Validation(nameof(request.KeyTarget), $"The key '{key}' must be one of the fields the rules fill.");
        }

        return new Checked(source.EntitySet, registry.FindImport(request.TargetSet)!.EntitySet);
    }

    // the fields an import of the target writes (not the key-only Id); of a dynamic set those of the properties of its current version a person types
    private async Task<Result<IReadOnlyList<ImportField>>> TargetFieldsAsync(string targetSet, CancellationToken cancellationToken)
    {
        if (registry.FindImport(targetSet) is not { } import)
        {
            return Error.NotFound("mapping.unknown_target", $"Records of '{targetSet}' cannot be written.");
        }

        var fields = (await ImportField.OfAsync(services, import, registry, cancellationToken)).Where(f => !f.KeyOnly);
        if (runtime.Current.Find(import.EntitySet) is { } set)
        {
            var version = set.Schema.CurrentVersion;
            var typed = set.Definition(version).Properties
                .Where(p => p.Formula is null && p.Type is not (DynamicPropertyType.Files or DynamicPropertyType.TimeSeries) && p.Reference is not { BelongsTo: true })
                .Select(p => (Member: set.MemberOf(version, p.Name), Property: p))
                .Where(m => m.Member is not null).ToDictionary(m => m.Member!, m => m.Property, StringComparer.Ordinal);
            // a property the schema requires is required of the mapping too (the record type carries no [Required]): the editor marks it without a rule;
            // its label is its title in the user's language where the schema has one
            fields = fields.Where(f => typed.ContainsKey(f.Name)).Select(f => f with
            {
                Required = f.Required || typed[f.Name].Required == RequiredMode.Block,
                Label = CultureTexts.In(typed[f.Name].Titles, CultureInfo.CurrentUICulture) ?? f.Label,
            });
        }

        return fields.ToList();
    }

    private async Task<Result<IReadOnlyList<DynamicMappedRecordDto>>> MapAsync(
        string sourceSet, IReadOnlyList<MappingRule> rules, IReadOnlyList<Guid>? ids, int take, CancellationToken cancellationToken)
    {
        if (ids?.Count > take)
        {
            return Error.Validation(nameof(ids), $"Choose at most {take} records.");
        }

        // the evaluator refuses a set the user may not read before a record is loaded
        if (await evaluator.ReadableAsync(sourceSet, cancellationToken) is { IsSuccess: false } refused)
        {
            return refused.Error!;
        }

        var set = registry.Find(sourceSet)!;
        var records = await (Task<List<object>>)typeof(DynamicMappings).GetMethod(nameof(RecordsAsync), BindingFlags.NonPublic | BindingFlags.Instance)!
            .MakeGenericMethod(set.EntityType).Invoke(this, [ids, take, cancellationToken])!;
        var mapped = await evaluator.EvaluateAsync(sourceSet, records, rules, cancellationToken);
        if (!mapped.IsSuccess)
        {
            return mapped.Error!;
        }

        return records.Select((record, i) => new DynamicMappedRecordDto((Guid)record.GetType().GetProperty("Id")!.GetValue(record)!, mapped.Value[i].Values, mapped.Value[i].Errors))
            .ToList();
    }

    // the rows the user sees through the set's OData list (tenant, row filters, data filters); the chosen ones, else the first by id
    private async Task<List<object>> RecordsAsync<T>(IReadOnlyList<Guid>? ids, int take, CancellationToken cancellationToken)
        where T : class
    {
        var query = await ODataEntityAccess.VisibleAsync<T>(services, cancellationToken);
        if (ids is { Count: > 0 })
        {
            var chosen = ids.Distinct().ToList();
            query = query.Where(e => chosen.Contains(EF.Property<Guid>(e, "Id")));
        }

        return [.. await query.OrderBy(e => EF.Property<Guid>(e, "Id")).Take(take).ToListAsync(cancellationToken)];
    }

    private static List<MappingRule> Rules(DynamicMapping mapping) =>
        JsonSerializer.Deserialize<List<MappingRule>>(mapping.Rules, JsonSerializerOptions.Web) ?? [];

    private static DynamicMappingDto Dto(DynamicMapping mapping, bool withRules) =>
        new(mapping.Id, mapping.Title, mapping.SourceSet, mapping.TargetSet, withRules ? Rules(mapping) : [], mapping.Version, mapping.KeyTarget);

    private static JsonNode? Json(object? value) => value switch
    {
        null => null,
        decimal number => JsonValue.Create(number),
        bool flag => JsonValue.Create(flag),
        DateOnly date => JsonValue.Create(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
        DateTimeOffset time => JsonValue.Create(time.ToString("O", CultureInfo.InvariantCulture)),
        _ => JsonValue.Create(Formulas.Values.Text(value)),
    };
}
