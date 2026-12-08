using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Coworkee.Search.Meilisearch;

/// <summary>
/// Meilisearch has no aliases: the alias is an index of that name, and a reindex swaps the fresh index's contents into it (<c>/swap-indexes</c>).
/// Document ids are kept in <c>cw_id</c>, the primary key <c>cw_key</c> is their base64url form (Meilisearch takes letters, digits, '-' and '_' only).
/// Filters compare dates as numbers: every date field gets a copy in epoch milliseconds under <c>cw_ts</c>, which also marks it as a date in the settings.
/// </summary>
internal sealed class MeilisearchIndex : ISearchIndex, IDisposable
{
    private const string IdField = "cw_id";
    private const string KeyField = "cw_key";
    private const string DatesField = "cw_ts";

    /// <summary>The facet values counted per field, like the terms aggregation of Elasticsearch.</summary>
    private const int FacetSize = 50;

    private static readonly string[] RankingRules = ["sort", "words", "typo", "proximity", "attribute", "exactness"];

    private readonly HttpClient _http;
    private readonly ConcurrentDictionary<string, IReadOnlyDictionary<string, SearchFieldType>> _types = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _ensureLock = new(1, 1);
    private bool _featuresEnabled;

    public MeilisearchIndex(string address, string? apiKey)
    {
        _http = new HttpClient { BaseAddress = new Uri(address.TrimEnd('/') + "/"), Timeout = TimeSpan.FromMinutes(2) };
        if (!string.IsNullOrEmpty(apiKey))
        {
            _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        }
    }

    public void Dispose()
    {
        _http.Dispose();
        _ensureLock.Dispose();
    }

    public async Task EnsureAsync(SearchSchema schema, CancellationToken cancellationToken)
    {
        await _ensureLock.WaitAsync(cancellationToken);
        try
        {
            using (var head = await _http.GetAsync($"indexes/{schema.Alias}", cancellationToken))
            {
                if (head.StatusCode == HttpStatusCode.NotFound)
                {
                    await CreateAsync(schema.Alias, cancellationToken);
                }
            }

            // fields are added; settings only grow, so an older process does not remove the fields of a newer one
            await ConfigureAsync(schema.Alias, schema, cancellationToken);
        }
        finally
        {
            _ensureLock.Release();
        }
    }

    public async Task<string> CreateIndexAsync(SearchSchema schema, CancellationToken cancellationToken)
    {
        var index = $"{schema.Alias}-{DateTime.UtcNow:yyyyMMddHHmmssfff}-{Guid.NewGuid().ToString("N")[..4]}";
        await CreateAsync(index, cancellationToken);
        await ConfigureAsync(index, schema, cancellationToken);
        return index;
    }

    public async Task SwapAsync(string alias, string index, CancellationToken cancellationToken)
    {
        using (var head = await _http.GetAsync($"indexes/{alias}", cancellationToken))
        {
            if (head.StatusCode == HttpStatusCode.NotFound)
            {
                await CreateAsync(alias, cancellationToken);
            }
        }

        // the swap exchanges documents and settings; the fresh index then holds the old contents
        await TaskAsync(HttpMethod.Post, "swap-indexes", new JsonArray(new JsonObject { ["indexes"] = new JsonArray(alias, index) }), cancellationToken);
        await TaskAsync(HttpMethod.Delete, $"indexes/{index}", null, cancellationToken);
        if (_types.TryRemove(index, out var types))
        {
            _types[alias] = types;
        }
        else
        {
            _types.TryRemove(alias, out _);
        }
    }

    public async Task<IReadOnlyList<SearchWriteError>> UpsertAsync(string target, IEnumerable<SearchDocument> documents, CancellationToken cancellationToken)
    {
        var types = await TypesAsync(target, cancellationToken);
        var errors = new List<SearchWriteError>();
        var batch = new JsonArray();
        var ids = new List<string>();
        foreach (var document in documents)
        {
            var body = (JsonObject)document.Body.DeepClone();
            body[IdField] = document.Id;
            body[KeyField] = Key(document.Id);
            if (Dates(body, types) is { } failure)
            {
                errors.Add(new SearchWriteError(document.Id, failure));
                continue;
            }

            batch.Add(body);
            ids.Add(document.Id);
        }

        if (batch.Count == 0)
        {
            return errors;
        }

        var task = await TaskAsync(HttpMethod.Post, $"indexes/{target}/documents?primaryKey={KeyField}", batch, cancellationToken, throwOnFailure: false);
        if (task["status"]?.GetValue<string>() != "succeeded")
        {
            // Meilisearch refuses a batch as a whole
            var reason = task["error"]?["message"]?.GetValue<string>() ?? task.ToJsonString();
            errors.AddRange(ids.Select(id => new SearchWriteError(id, reason)));
        }

        return errors;
    }

    public async Task DeleteAsync(string target, IEnumerable<string> ids, CancellationToken cancellationToken)
    {
        var keys = new JsonArray([.. ids.Select(id => (JsonNode)Key(id))]);
        if (keys.Count > 0)
        {
            await TaskAsync(HttpMethod.Post, $"indexes/{target}/documents/delete-batch", keys, cancellationToken);
        }
    }

    public async Task DeleteWhereAsync(string target, IReadOnlyList<SearchFilter> filters, CancellationToken cancellationToken)
    {
        var types = await TypesAsync(target, cancellationToken);
        if (Filter(filters, types) is { } filter)
        {
            await TaskAsync(HttpMethod.Post, $"indexes/{target}/documents/delete", new JsonObject { ["filter"] = filter }, cancellationToken);
        }
        else
        {
            await TaskAsync(HttpMethod.Delete, $"indexes/{target}/documents", null, cancellationToken);
        }
    }

    public async Task<SearchResult> SearchAsync(string alias, SearchQuery query, CancellationToken cancellationToken)
    {
        var types = await TypesAsync(alias, cancellationToken);
        var offset = query.Cursor is { Length: > 0 } cursor ? Offset(cursor) : 0;
        var size = Math.Clamp(query.Size, 0, 1000);
        var hasTerm = !string.IsNullOrWhiteSpace(query.Term) && query.TextFields.Count > 0;

        // without a term the hits keep the order of their ids, like with Elasticsearch; with one, an explicit sort comes before the relevance (ranking rule sort first)
        var sort = new JsonArray([.. query.Sort.Select(s => (JsonNode)$"{Sortable(s.Field, types)}:{(s.Descending ? "desc" : "asc")}")]);
        if (!hasTerm || query.Sort.Count > 0)
        {
            sort.Add($"{IdField}:asc");
        }

        var include = query.Include.Count == 0 ? null : query.Include;
        var unselected = query.Facets.Where(f => query.FacetFilters.All(s => s.Field != f)).ToList();
        var main = await RunAsync(alias, query, types, [.. query.Filters, .. query.FacetFilters], unselected, sort, offset, size, include, cancellationToken);
        var facets = new Dictionary<string, IReadOnlyList<FacetValue>>(StringComparer.Ordinal);
        foreach (var facet in unselected)
        {
            facets[facet] = Facet(main.Facets, facet);
        }

        // a selected facet counts its values under the other selections only, so further values of it stay selectable
        foreach (var facet in query.Facets.Except(unselected))
        {
            var counted = await RunAsync(alias, query, types, [.. query.Filters, .. query.FacetFilters.Where(f => f.Field != facet)], [facet], [], 0, 0, null, cancellationToken);
            facets[facet] = Facet(counted.Facets, facet);
        }

        var next = main.Hits.Count > 0 && main.Hits.Count == query.Size
            ? Convert.ToBase64String(Encoding.UTF8.GetBytes(new JsonArray(offset + size).ToJsonString()))
            : null;
        return new SearchResult(main.Hits, main.Total, facets, next);
    }

    public async Task<IReadOnlyList<SearchHit>> SuggestAsync(string alias, string prefix, IReadOnlyList<string> fields, IReadOnlyList<SearchFilter> filters, int size, CancellationToken cancellationToken)
    {
        var types = await TypesAsync(alias, cancellationToken);
        // Meilisearch matches the last word as a prefix and forgives typos by itself
        var body = new JsonObject
        {
            ["q"] = prefix,
            ["attributesToSearchOn"] = Names(fields),
            ["attributesToRetrieve"] = Names([.. fields, IdField]),
            ["limit"] = Math.Clamp(size, 1, 50),
            ["showRankingScore"] = true,
        };
        if (Filter(filters, types) is { } filter)
        {
            body["filter"] = filter;
        }

        var response = (await SendAsync(HttpMethod.Post, $"indexes/{alias}/search", body, cancellationToken))!.AsObject();
        return [.. response["hits"]!.AsArray().Select(h => Hit(h!.AsObject(), fields))];
    }

    private async Task<(List<SearchHit> Hits, long Total, JsonObject? Facets)> RunAsync(string alias, SearchQuery query, IReadOnlyDictionary<string, SearchFieldType> types,
        IReadOnlyList<SearchFilter> filters, IReadOnlyList<string> facets, JsonArray sort, int offset, int size, IReadOnlyList<string>? include, CancellationToken cancellationToken)
    {
        var filter = Filter(filters, types);
        var hasTerm = !string.IsNullOrWhiteSpace(query.Term) && query.TextFields.Count > 0;
        var words = hasTerm && !query.Exact && !query.AllWords
            ? query.Term!.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            : [];

        JsonObject Query(string? term)
        {
            var body = new JsonObject
            {
                ["attributesToRetrieve"] = Names(include is null ? [IdField] : [.. include, IdField]),
                ["showRankingScore"] = true,
            };
            if (term is not null)
            {
                body["q"] = term;
                body["attributesToSearchOn"] = Names(query.TextFields);
                body["matchingStrategy"] = "all";
            }

            if (filter is not null)
            {
                body["filter"] = filter;
            }

            if (sort.Count > 0)
            {
                body["sort"] = sort.DeepClone();
            }

            return body;
        }

        JsonObject response;
        if (words.Length > 1)
        {
            // any word is enough: Meilisearch only drops words in a fixed order, so one query per word, merged (federated search keeps each document once)
            var federation = new JsonObject { ["offset"] = offset, ["limit"] = size };
            if (facets.Count > 0)
            {
                federation["facetsByIndex"] = new JsonObject { [alias] = Names(facets) };
                federation["mergeFacets"] = new JsonObject { ["maxValuesPerFacet"] = 100 };
            }

            response = (await SendAsync(HttpMethod.Post, "multi-search", new JsonObject
            {
                ["federation"] = federation,
                ["queries"] = new JsonArray([.. words.Select(word =>
                {
                    var body = Query(word);
                    body["indexUid"] = alias;
                    return (JsonNode)body;
                })]),
            }, cancellationToken))!.AsObject();
        }
        else
        {
            var term = !hasTerm ? null : query.Exact ? $"\"{query.Term!.Replace("\"", " ", StringComparison.Ordinal)}\"" : query.Term;
            var body = Query(term);
            // pages count exactly (up to maxTotalHits), offsets only estimate; a cursor is always a multiple of the size it was made with
            if (size > 0 && offset % size == 0)
            {
                body["page"] = offset / size + 1;
                body["hitsPerPage"] = size;
            }
            else if (size == 0)
            {
                body["page"] = 1;
                body["hitsPerPage"] = 0;
            }
            else
            {
                body["offset"] = offset;
                body["limit"] = size;
            }

            if (facets.Count > 0)
            {
                body["facets"] = Names(facets);
            }

            response = (await SendAsync(HttpMethod.Post, $"indexes/{alias}/search", body, cancellationToken))!.AsObject();
        }

        var hits = response["hits"]!.AsArray().Select(h => Hit(h!.AsObject(), include)).ToList();
        var total = (response["totalHits"] ?? response["estimatedTotalHits"])?.GetValue<long>() ?? hits.Count;
        return (hits, total, response["facetDistribution"] as JsonObject);
    }

    private static SearchHit Hit(JsonObject hit, IReadOnlyList<string>? include)
    {
        var score = hit["_rankingScore"]?.GetValueKind() == JsonValueKind.Number ? hit["_rankingScore"]!.GetValue<double>() : (double?)null;
        var id = hit[IdField]!.GetValue<string>();
        if (include is null)
        {
            return new SearchHit(id, score, null);
        }

        foreach (var name in new[] { "_rankingScore", "_federation", KeyField, DatesField }.Concat(include.Contains(IdField) ? [] : [IdField]))
        {
            hit.Remove(name);
        }

        return new SearchHit(id, score, hit);
    }

    private static List<FacetValue> Facet(JsonObject? distribution, string facet) =>
        distribution?[facet] is JsonObject values
            ? [.. values.Select(v => new FacetValue(v.Key, v.Value!.GetValue<long>())).OrderByDescending(v => v.Count).ThenBy(v => v.Value, StringComparer.Ordinal).Take(FacetSize)]
            : [];

    private async Task CreateAsync(string index, CancellationToken cancellationToken)
    {
        var task = await TaskAsync(HttpMethod.Post, "indexes", new JsonObject { ["uid"] = index, ["primaryKey"] = KeyField }, cancellationToken, throwOnFailure: false);
        if (task["status"]?.GetValue<string>() != "succeeded" && task["error"]?["code"]?.GetValue<string>() != "index_already_exists")
        {
            throw Failed(task);
        }
    }

    private async Task ConfigureAsync(string index, SearchSchema schema, CancellationToken cancellationToken)
    {
        await EnableFeaturesAsync(cancellationToken);
        var current = (await SendAsync(HttpMethod.Get, $"indexes/{index}/settings", null, cancellationToken))!.AsObject();
        var dates = schema.Fields.Where(f => f.Type == SearchFieldType.Date).Select(f => Shadow(f.Name)).ToList();
        string[] Merge(string setting, IEnumerable<string> wanted) =>
            [.. (current[setting] as JsonArray ?? []).Select(n => n!.GetValue<string>()).Where(n => n != "*").Concat(wanted).Distinct(StringComparer.Ordinal)];

        var settings = new JsonObject
        {
            // text and keywords are searched, like the text sub field of keywords in Elasticsearch
            ["searchableAttributes"] = Names(Merge("searchableAttributes", schema.Fields.Where(f => f.Type is SearchFieldType.Text or SearchFieldType.Keyword).Select(f => f.Name))),
            ["filterableAttributes"] = Names(Merge("filterableAttributes", [IdField, .. schema.Fields.Select(f => f.Name), .. dates])),
            ["sortableAttributes"] = Names(Merge("sortableAttributes", [IdField, .. schema.Fields.Where(f => f.Type != SearchFieldType.Date).Select(f => f.Name), .. dates])),
            ["rankingRules"] = Names(RankingRules),
            ["pagination"] = new JsonObject { ["maxTotalHits"] = 100_000 },
            ["faceting"] = new JsonObject { ["maxValuesPerFacet"] = 100, ["sortFacetValuesBy"] = new JsonObject { ["*"] = "count" } },
        };

        // a settings update reindexes the documents: only when something changed
        if (settings.Any(s => !JsonNode.DeepEquals(Normalized(s.Value), Normalized(current[s.Key]))))
        {
            await TaskAsync(HttpMethod.Patch, $"indexes/{index}/settings", settings, cancellationToken);
        }

        Remember(index, schema);
    }

    // searchable attributes keep their order (it ranks), the others are sets
    private static JsonNode? Normalized(JsonNode? node) => node is JsonArray array && array.All(n => n is JsonValue)
        ? new JsonArray([.. array.Select(n => (JsonNode)n!.GetValue<string>())])
        : node?.DeepClone();

    /// <summary>The substring filter (CONTAINS) is an experimental feature of Meilisearch, switched on for the whole instance.</summary>
    private async Task EnableFeaturesAsync(CancellationToken cancellationToken)
    {
        if (!_featuresEnabled)
        {
            await SendAsync(HttpMethod.Patch, "experimental-features", new JsonObject { ["containsFilter"] = true }, cancellationToken);
            _featuresEnabled = true;
        }
    }

    private void Remember(string index, SearchSchema schema)
    {
        var known = _types.GetValueOrDefault(index) ?? new Dictionary<string, SearchFieldType>();
        _types[index] = known.Concat(schema.Fields.Where(f => !known.ContainsKey(f.Name)).Select(f => KeyValuePair.Create(f.Name, f.Type))).ToDictionary(StringComparer.Ordinal);
    }

    /// <summary>Field types after a restart: the settings know which fields are dates (their copy under cw_ts); the others need no type for filters.</summary>
    private async Task<IReadOnlyDictionary<string, SearchFieldType>> TypesAsync(string target, CancellationToken cancellationToken)
    {
        if (_types.TryGetValue(target, out var known))
        {
            return known;
        }

        var filterable = await SendAsync(HttpMethod.Get, $"indexes/{target}/settings/filterable-attributes", null, cancellationToken) as JsonArray ?? [];
        var types = filterable.Select(n => n!.GetValue<string>()).Where(n => n.StartsWith(DatesField + ".", StringComparison.Ordinal))
            .ToDictionary(n => n[(DatesField.Length + 1)..], _ => SearchFieldType.Date, StringComparer.Ordinal);
        _types[target] = types;
        return types;
    }

    /// <summary>Copies every date of the document as epoch milliseconds under cw_ts; null when all dates parse, otherwise the reason (Elasticsearch refuses such documents too).</summary>
    private static string? Dates(JsonObject body, IReadOnlyDictionary<string, SearchFieldType> types)
    {
        var copies = new JsonObject();
        foreach (var (field, _) in types.Where(t => t.Value == SearchFieldType.Date))
        {
            var value = Value(body, field);
            if (value is null)
            {
                continue;
            }

            JsonNode? Millis(JsonNode? item) => item is null ? null : Epoch(item.GetValueKind() == JsonValueKind.String ? item.GetValue<string>() : item.ToJsonString()) is { } ms ? ms : throw new FormatException(item.ToJsonString());
            try
            {
                copies[field] = value is JsonArray items ? new JsonArray([.. items.Select(Millis)]) : Millis(value);
            }
            catch (FormatException exception)
            {
                return $"The field {field} is a date, {exception.Message} is none.";
            }
        }

        if (copies.Count > 0)
        {
            body[DatesField] = copies;
        }

        return null;
    }

    /// <summary>A value at a dotted name: a key with the dots, or nested objects.</summary>
    private static JsonNode? Value(JsonObject body, string field)
    {
        if (body.TryGetPropertyValue(field, out var direct))
        {
            return direct;
        }

        var dot = field.IndexOf('.', StringComparison.Ordinal);
        while (dot > 0)
        {
            if (body[field[..dot]] is JsonObject nested && Value(nested, field[(dot + 1)..]) is { } found)
            {
                return found;
            }

            dot = field.IndexOf('.', dot + 1);
        }

        return null;
    }

    private static long? Epoch(string value) =>
        long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var millis) ? millis
        : DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date) ? date.ToUnixTimeMilliseconds()
        : null;

    private static string? Filter(IReadOnlyList<SearchFilter> filters, IReadOnlyDictionary<string, SearchFieldType> types) =>
        filters.Count == 0 ? null : string.Join(" AND ", filters.Select(f => $"({Condition(f, types)})"));

    private static string Condition(SearchFilter filter, IReadOnlyDictionary<string, SearchFieldType> types)
    {
        var values = filter.Values ?? [];
        var date = types.GetValueOrDefault(filter.Field) == SearchFieldType.Date;
        var field = Quote(date ? Shadow(filter.Field) : filter.Field);
        string Literal(string value) => date
            ? (Epoch(value) ?? throw new SearchIndexException($"{value} is no date of {filter.Field}.", isInvalidRequest: true)).ToString(CultureInfo.InvariantCulture)
            : Quote(value);
        string List() => $"[{string.Join(", ", values.Select(Literal))}]";
        string Contains() => string.Join(" OR ", values.Select(v => $"{field} CONTAINS {Quote(v)}"));

        return filter.Operator switch
        {
            FilterOperator.HasValue => $"{field} EXISTS AND NOT {field} IS NULL AND NOT {field} IS EMPTY",
            FilterOperator.HasNoValue => $"{field} NOT EXISTS OR {field} IS NULL OR {field} IS EMPTY",
            FilterOperator.Equals or FilterOperator.IdentifierEquals => $"{field} IN {List()}",
            FilterOperator.NotEquals or FilterOperator.IdentifierNotEquals => $"NOT {field} IN {List()}",
            FilterOperator.Contains => Contains(),
            FilterOperator.DoesNotContain => $"NOT ({Contains()})",
            FilterOperator.FuzzyEquals or FilterOperator.FuzzyContains =>
                throw new SearchIndexException($"Meilisearch has no fuzzy filters ({filter.Operator} on {filter.Field}); its full text search forgives typos instead.", isInvalidRequest: true),
            FilterOperator.GreaterThanOrEquals => $"{field} >= {Literal(values[0])}",
            FilterOperator.LessThanOrEquals => $"{field} <= {Literal(values[0])}",
            FilterOperator.Between => $"{field} {Literal(values[0])} TO {Literal(values[1])}",
            _ => throw new ArgumentOutOfRangeException(nameof(filter), filter.Operator, "Unknown operator."),
        };
    }

    private static string Quote(string value) => $"\"{value.Replace(@"\", @"\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)}\"";

    private static string Shadow(string field) => $"{DatesField}.{field}";

    private static string Sortable(string field, IReadOnlyDictionary<string, SearchFieldType> types) =>
        types.GetValueOrDefault(field) == SearchFieldType.Date ? Shadow(field) : field;

    private static string Key(string id) => Convert.ToBase64String(Encoding.UTF8.GetBytes(id)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static JsonArray Names(IEnumerable<string> names) => new([.. names.Select(n => (JsonNode)n)]);

    private static int Offset(string cursor)
    {
        try
        {
            if (JsonNode.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(cursor))) is JsonArray { Count: 1 } values && values[0] is JsonValue value && value.TryGetValue(out int offset) && offset >= 0)
            {
                return offset;
            }
        }
        catch (Exception exception) when (exception is FormatException or JsonException)
        {
        }

        throw new SearchIndexException("The cursor does not belong to this search.", isInvalidRequest: true);
    }

    /// <summary>Writes are tasks; this waits until the task is done, like <c>refresh=wait_for</c> of Elasticsearch.</summary>
    private async Task<JsonObject> TaskAsync(HttpMethod method, string path, JsonNode? body, CancellationToken cancellationToken, bool throwOnFailure = true)
    {
        var enqueued = (await SendAsync(method, path, body, cancellationToken))!.AsObject();
        var uid = enqueued["taskUid"]!.GetValue<long>();
        var delay = TimeSpan.FromMilliseconds(10);
        while (true)
        {
            var task = (await SendAsync(HttpMethod.Get, $"tasks/{uid}", null, cancellationToken))!.AsObject();
            switch (task["status"]?.GetValue<string>())
            {
                case "succeeded":
                    return task;
                case "failed" or "canceled":
                    return throwOnFailure ? throw Failed(task) : task;
            }

            await Task.Delay(delay, cancellationToken);
            delay = TimeSpan.FromMilliseconds(Math.Min(delay.TotalMilliseconds * 2, 250));
        }
    }

    private static SearchIndexException Failed(JsonObject task) =>
        new($"Meilisearch failed the task {task["type"]}: {task["error"]?["message"] ?? task.ToJsonString()}", isInvalidRequest: task["error"]?["type"]?.GetValue<string>() == "invalid_request");

    private async Task<JsonNode?> SendAsync(HttpMethod method, string path, JsonNode? body, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, path) { Content = body is null ? null : new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };
        using var response = await _http.SendAsync(request, cancellationToken);
        var text = await Read(response, cancellationToken);
        return text.Length == 0 ? null : JsonNode.Parse(text);
    }

    private static async Task<string> Read(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var text = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var status = (int)response.StatusCode;
            throw new SearchIndexException($"Meilisearch answered {status}: {(text.Length > 2000 ? text[..2000] : text)}", isInvalidRequest: status == 400);
        }

        return text;
    }
}
