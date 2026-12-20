using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Coworkee.Application.Authorization;
using Coworkee.BackgroundJobs;
using Coworkee.Contracts.ExternalApis;
using Coworkee.Core.Results;
using Coworkee.Core.Security;
using Coworkee.Infrastructure.Persistence;
using Coworkee.OData;
using Coworkee.OData.Mapping;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Coworkee.ExternalApis;

/// <summary>
/// Turns records into jobs: the binding's rules evaluated as the current user (what he may read, through his data filters), the values placed in
/// path, query, headers and body, one job per call (per record, or one for all in an array or object body). The jobs run in the background.
/// </summary>
internal sealed class ExternalApiSender(
    CoworkeeDbContext db, ODataEntityRegistry registry, MappingEvaluator evaluator, IBackgroundJobs jobs, IPermissionChecker permissions, ICurrentUser currentUser,
    IOptions<ExternalApiOptions> options, IServiceProvider services)
{
    private sealed record Planned(Guid? RecordId, IReadOnlyDictionary<string, object?> Values, JsonNode? Body);

    /// <summary>The bindings of the set the user may start: he may send and read the set.</summary>
    public async Task<Result<IReadOnlyList<ExternalApiOfferDto>>> OffersAsync(string entitySet, CancellationToken cancellationToken)
    {
        if (registry.Find(entitySet) is not { } set || !await ODataEntityAccess.IsGrantedAsync(services, set.EntityType, cancellationToken))
        {
            return Result<IReadOnlyList<ExternalApiOfferDto>>.Success([]);
        }

        var bindings = await db.Set<ExternalApiBinding>().AsNoTracking().Where(b => b.EntitySet == set.EntitySet).OrderBy(b => b.Title).ToListAsync(cancellationToken);
        var keys = await FullKeysAsync(cancellationToken);
        return bindings.Where(b => keys.ContainsKey(b.OperationId)).Select(b => new ExternalApiOfferDto(b.Id, b.Title, keys[b.OperationId])).ToList();
    }

    internal async Task<Dictionary<Guid, string>> FullKeysAsync(CancellationToken cancellationToken)
    {
        var connections = await db.Set<ExternalApiConnection>().AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Key, cancellationToken);
        return (await db.Set<ExternalApiOperation>().AsNoTracking().Select(o => new { o.Id, o.ConnectionId, o.Key }).ToListAsync(cancellationToken))
            .Where(o => connections.ContainsKey(o.ConnectionId)).ToDictionary(o => o.Id, o => $"{connections[o.ConnectionId]}.{o.Key}");
    }

    /// <summary>The records of the binding's set (those the user sees among <paramref name="ids"/>) as jobs of its operation.</summary>
    public async Task<Result<IReadOnlyList<ExternalApiJobDto>>> SendAsync(Guid bindingId, IReadOnlyList<Guid> ids, CancellationToken cancellationToken)
    {
        if (await db.Set<ExternalApiBinding>().AsNoTracking().FirstOrDefaultAsync(b => b.Id == bindingId, cancellationToken) is not { } binding
            || await db.Set<ExternalApiOperation>().AsNoTracking().FirstOrDefaultAsync(o => o.Id == binding.OperationId, cancellationToken) is not { } operation)
        {
            return Error.NotFound("external_apis.not_found", "The action does not exist.");
        }

        var chosen = ids.Distinct().ToList();
        if (chosen.Count == 0 || chosen.Count > options.Value.MostRecords)
        {
            return Error.Validation("Ids", $"Choose between 1 and {options.Value.MostRecords} records.");
        }

        if (registry.Find(binding.EntitySet) is not { } set)
        {
            return Error.NotFound("external_apis.unknown_set", $"There is no set '{binding.EntitySet}'.");
        }

        var readable = await evaluator.ReadableAsync(set.EntitySet, cancellationToken);
        if (!readable.IsSuccess)
        {
            return readable.Error!;
        }

        var records = await (Task<List<object>>)typeof(ExternalApiSender).GetMethod(nameof(RecordsAsync), BindingFlags.NonPublic | BindingFlags.Instance)!
            .MakeGenericMethod(set.EntityType).Invoke(this, [chosen, cancellationToken])!;
        if (records.Count < chosen.Count)
        {
            return Error.NotFound("external_apis.records", "Some of the records do not exist or are not yours to see.");
        }

        var mapped = await evaluator.EvaluateAsync(set.EntitySet, records, ExternalApiAdmin.Rules(binding), cancellationToken);
        if (!mapped.IsSuccess)
        {
            return mapped.Error!;
        }

        var items = new List<Planned>();
        for (var i = 0; i < records.Count; i++)
        {
            var id = (Guid)records[i].GetType().GetProperty("Id")!.GetValue(records[i])!;
            if (mapped.Value[i].Errors.FirstOrDefault() is { Key: { } target, Value: { } why })
            {
                return Error.Validation("Rules", $"Record {id}: {target}: {why}");
            }

            items.Add(Item(id, mapped.Value[i].Values));
        }

        return await QueueAsync(operation, binding, set.EntitySet, items, cancellationToken);
    }

    /// <summary>JSON objects as jobs of the operation named <c>&lt;connection&gt;.&lt;operation&gt;</c>: parameters read members of their name, the body is the object.</summary>
    public async Task<Result<IReadOnlyList<ExternalApiJobDto>>> SendRecordsAsync(string operationKey, IReadOnlyList<JsonElement> records, CancellationToken cancellationToken)
    {
        if (await FindAsync(operationKey, cancellationToken) is not { } operation)
        {
            return Error.NotFound("external_apis.not_found", $"There is no operation '{operationKey}'.");
        }

        if (records.Count == 0 || records.Count > options.Value.MostRecords || records.Any(r => r.ValueKind != JsonValueKind.Object))
        {
            return Error.Validation("Records", $"Between 1 and {options.Value.MostRecords} JSON objects.");
        }

        var items = records.Select(record =>
        {
            var values = record.EnumerateObject().GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => (object?)g.First().Value, StringComparer.OrdinalIgnoreCase);
            return new Planned(values.GetValueOrDefault("id") is JsonElement { ValueKind: JsonValueKind.String } id && Guid.TryParse(id.GetString(), out var guid) ? guid : null,
                values, JsonNode.Parse(record.GetRawText()));
        }).ToList();
        return await QueueAsync(operation, null, null, items, cancellationToken);
    }

    /// <summary>A follow-up of a job that succeeded: <c>id</c> is the job's result id, other parameters read the members of its result.</summary>
    public async Task<Result<IReadOnlyList<ExternalApiJobDto>>> FollowUpAsync(ExternalApiJob job, Guid operationId, CancellationToken cancellationToken)
    {
        if (job.Status != ExternalApiJobStatus.Succeeded
            || await db.Set<ExternalApiOperation>().AsNoTracking().FirstOrDefaultAsync(o => o.Id == operationId && o.FollowUpOf == job.OperationId, cancellationToken) is not { } operation)
        {
            return Error.Validation("OperationId", "The operation does not follow this job, or the job has not succeeded.");
        }

        var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        JsonNode? result = null;
        try
        {
            result = job.Result is { Length: > 0 } text ? JsonNode.Parse(text) : null;
        }
        catch (JsonException)
        {
            // an answer that is no JSON gives no values
        }

        if (result is JsonObject members)
        {
            foreach (var (name, value) in members)
            {
                values.TryAdd(name, value is null ? null : JsonSerializer.Deserialize<JsonElement>(value.ToJsonString()));
            }
        }

        if (job.ResultId is { } id)
        {
            values["id"] = id;
        }

        return await QueueAsync(operation, null, job.EntitySet, [new Planned(job.RecordIds.FirstOrDefault() is var first && first != Guid.Empty ? first : null, values, result)], cancellationToken);
    }

    internal async Task<ExternalApiOperation?> FindAsync(string operationKey, CancellationToken cancellationToken)
    {
        var dot = operationKey.IndexOf('.', StringComparison.Ordinal);
        if (dot <= 0)
        {
            return null;
        }

        var (connectionKey, key) = (operationKey[..dot], operationKey[(dot + 1)..]);
        var connection = await db.Set<ExternalApiConnection>().AsNoTracking().FirstOrDefaultAsync(c => c.Key == connectionKey, cancellationToken);
        return connection is null ? null : await db.Set<ExternalApiOperation>().AsNoTracking().FirstOrDefaultAsync(o => o.ConnectionId == connection.Id && o.Key == key, cancellationToken);
    }

    private static Planned Item(Guid id, IReadOnlyDictionary<string, object?> mapped)
    {
        var values = new Dictionary<string, object?>(StringComparer.Ordinal);
        var body = new JsonObject();
        foreach (var (target, value) in mapped)
        {
            if (target.StartsWith("body.", StringComparison.Ordinal))
            {
                Set(body, target[5..].Split('.'), JsonSerializer.SerializeToNode(value));
            }
            else
            {
                values[target] = value;
            }
        }

        return new Planned(id, values, body);
    }

    private static void Set(JsonObject target, string[] path, JsonNode? value)
    {
        for (var i = 0; i < path.Length - 1; i++)
        {
            if (target[path[i]] is not JsonObject inner)
            {
                inner = [];
                target[path[i]] = inner;
            }

            target = inner;
        }

        target[path[^1]] = value;
    }

    private async Task<Result<IReadOnlyList<ExternalApiJobDto>>> QueueAsync(
        ExternalApiOperation operation, ExternalApiBinding? binding, string? entitySet, IReadOnlyList<Planned> items, CancellationToken cancellationToken)
    {
        // one call for all with an array or object body; one per record otherwise
        var calls = operation.BodyMode is ExternalApiBodyMode.Array or ExternalApiBodyMode.Object ? [items] : items.Select(i => (IReadOnlyList<Planned>)[i]).ToList();
        var made = new List<ExternalApiJob>();
        foreach (var call in calls)
        {
            var first = call[0];
            var url = Url(operation, first.Values);
            if (!url.IsSuccess)
            {
                return url.Error!;
            }

            var headers = operation.Parameters.Where(p => p.In == ExternalApiParameterLocation.Header)
                .Select(p => (p.Name, Value: Text(first.Values.GetValueOrDefault(p.Name)) ?? p.Value)).Where(h => h.Value is not null)
                .ToDictionary(h => h.Name, h => h.Value!);
            var body = Body(operation, call)?.ToJsonString();
            if (url.Value.Length > MostUrlLength || body?.Length > MostBodyLength)
            {
                return Error.Validation("Rules", url.Value.Length > MostUrlLength ? "The address with the record's values is too long." : "The body is too large.");
            }

            var job = new ExternalApiJob
            {
                OperationId = operation.Id,
                BindingId = binding?.Id,
                EntitySet = entitySet,
                RecordIds = [.. call.Select(i => i.RecordId).OfType<Guid>()],
                Url = url.Value,
                Headers = headers,
                Body = body,
                Status = ExternalApiJobStatus.Queued,
            };
            db.Add(job);
            made.Add(job);
        }

        // saved here and not by the pipeline: the job reads its row, so the row is there before the queue has the job
        await db.SaveChangesAsync(cancellationToken);
        foreach (var job in made)
        {
            jobs.Enqueue<ExternalApiJobRunner, Guid>(job.Id);
        }

        var title = operation.Title;
        return made.Select(j => ExternalApiJobs.Dto(j, title)).ToList();
    }

    /// <summary>The longest address of a call (the column is 8000; the base address comes before it).</summary>
    internal const int MostUrlLength = 6000;

    // ponytail: a fixed cap for one call's body, an option when an API takes larger documents
    internal const int MostBodyLength = 10_000_000;

    private static Result<string> Url(ExternalApiOperation operation, IReadOnlyDictionary<string, object?> values)
    {
        var path = operation.Path;
        var query = new List<string>();
        foreach (var parameter in operation.Parameters.Where(p => p.In != ExternalApiParameterLocation.Header))
        {
            var value = Text(values.GetValueOrDefault(parameter.Name)) ?? parameter.Value;
            if (value is null)
            {
                if (parameter.Required || parameter.In == ExternalApiParameterLocation.Path)
                {
                    return Error.Validation("Rules", $"The parameter '{parameter.Name}' has no value.");
                }

                continue;
            }

            if (parameter.In == ExternalApiParameterLocation.Path)
            {
                // a dot segment would lead to another endpoint of the API (escaping leaves dots alone)
                if (value.Trim() is "." or "..")
                {
                    return Error.Validation("Rules", $"The parameter '{parameter.Name}' may not be '{value.Trim()}'.");
                }

                path = path.Replace("{" + parameter.Name + "}", Uri.EscapeDataString(value), StringComparison.Ordinal);
            }
            else
            {
                query.Add($"{Uri.EscapeDataString(parameter.Name)}={Uri.EscapeDataString(value)}");
            }
        }

        return query.Count == 0 ? path : $"{path}{(path.Contains('?', StringComparison.Ordinal) ? "&" : "?")}{string.Join('&', query)}";
    }

    private static JsonNode? Body(ExternalApiOperation operation, IReadOnlyList<Planned> call) => operation.BodyMode switch
    {
        ExternalApiBodyMode.None => null,
        ExternalApiBodyMode.PerRecord => call[0].Body?.DeepClone(),
        _ when operation.BodyMode == ExternalApiBodyMode.Array => new JsonArray([.. call.Select(i => i.Body?.DeepClone())]),
        _ => Envelope(operation.ItemsPath!, new JsonArray([.. call.Select(i => i.Body?.DeepClone())])),
    };

    private static JsonObject Envelope(string itemsPath, JsonArray items)
    {
        var envelope = new JsonObject();
        Set(envelope, itemsPath.Split('.'), items);
        return envelope;
    }

    /// <summary>A value as it goes into a path, query or header: invariant numbers, ISO dates, lower case booleans.</summary>
    internal static string? Text(object? value) => value switch
    {
        null => null,
        string text => text,
        bool flag => flag ? "true" : "false",
        DateOnly date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        DateTimeOffset time => time.ToString("O", CultureInfo.InvariantCulture),
        JsonElement { ValueKind: JsonValueKind.Null or JsonValueKind.Undefined } => null,
        JsonElement { ValueKind: JsonValueKind.String } element => element.GetString(),
        JsonElement element => element.GetRawText(),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString(),
    };

    // the rows the user sees through the set's OData list (tenant, row filters, data filters)
    private async Task<List<object>> RecordsAsync<T>(IReadOnlyList<Guid> ids, CancellationToken cancellationToken)
        where T : class
    {
        var query = await ODataEntityAccess.VisibleAsync<T>(services, cancellationToken);
        return [.. await query.Where(e => ids.Contains(EF.Property<Guid>(e, "Id"))).OrderBy(e => EF.Property<Guid>(e, "Id")).ToListAsync(cancellationToken)];
    }

    internal Task<bool> ManagesAsync(CancellationToken cancellationToken) => permissions.IsGrantedAsync(ExternalApiPermissions.Manage, cancellationToken);

    internal Guid? UserId => currentUser.UserId;
}
