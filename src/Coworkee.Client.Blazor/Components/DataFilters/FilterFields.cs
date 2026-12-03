using System.Text.Json;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.DataFilters;
using Coworkee.Contracts.Query;
using Microsoft.Extensions.Logging;

namespace Coworkee.Client.Blazor.Components.DataFilters;

/// <summary>
/// The fields of a row filter on an entity set for the query builder, as the data filter editor and the webhook filters show them: a key field (a foreign
/// key such as BrandId) picks rows of the set it points to by their text, and the rules keep their labels.
/// </summary>
public sealed class FilterFields(IServiceProvider services, CoworkeeLocalizer l, ILogger logger)
{
    private Dictionary<string, DataFilterReferenceDto> _references = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The query fields of <paramref name="fields"/>; a protected one is labelled as such, a key field gets a row picker.</summary>
    public IReadOnlyList<QueryField> Of(IReadOnlyList<DataFilterFieldDto> fields)
    {
        _references = fields.Where(f => f.Reference is { Text.Count: > 0 }).ToDictionary(f => f.Name, f => f.Reference!, StringComparer.OrdinalIgnoreCase);
        return [.. fields.Select(f => new QueryField(f.Name, f.Protected ? l["{0} (only some users see it)", f.Name] : f.Name, f.Type)
        {
            Nullable = f.Nullable,
            Flags = f.Flags,
            Options = f.Options,
            Lookup = _references.TryGetValue(f.Name, out var reference) ? (text, ct) => PickAsync(reference, text, ct) : null,
        })];
    }

    /// <summary>Paths the query names that are no field (any more): shown as written, with their operator.</summary>
    public static IReadOnlyList<QueryField> WithUnresolved(IReadOnlyList<QueryField> fields, QueryGroup query)
    {
        var missing = query.Rules()
            .Where(r => r.Field is { Length: > 0 } && !fields.Any(f => string.Equals(f.Name, r.Field, StringComparison.OrdinalIgnoreCase)))
            .GroupBy(r => r.Field!, StringComparer.OrdinalIgnoreCase)
            .Select(g => new QueryField(g.Key, g.Key, QueryFieldType.Text) { Operators = [.. g.Select(r => r.Operator).Distinct()] })
            .ToList();
        return missing.Count > 0 ? [.. fields, .. missing] : fields;
    }

    /// <summary>Paths through more than one navigation the query names that the fields lack: the server adds them with their type.</summary>
    public static IReadOnlyList<string> DeeperPaths(IReadOnlyList<QueryField> fields, QueryGroup query) =>
    [
        .. query.Rules().Select(r => r.Field).OfType<string>()
            .Where(f => f.IndexOfAny(['.', '/']) > 0 && !fields.Any(k => string.Equals(k.Name, f, StringComparison.OrdinalIgnoreCase)))
            .Distinct(StringComparer.OrdinalIgnoreCase),
    ];

    /// <summary>Keys stored without a label (saved before the picker, or through the API) read as the rows' text, not as Guids.</summary>
    public async Task LabelKeysAsync(QueryGroup query)
    {
        foreach (var group in query.Rules().Where(r => r.Field is not null && _references.ContainsKey(r.Field)).GroupBy(r => _references[r.Field!]))
        {
            var unlabeled = group.SelectMany(r => Keys(r).Where(k => r.Labels?.ContainsKey(k) != true)).Distinct().Where(k => Guid.TryParse(k, out _)).ToList();
            if (unlabeled.Count == 0)
            {
                continue;
            }

            var reference = group.Key;
            var rows = await RowsAsync(reference, $"{reference.Key} in ({string.Join(',', unlabeled)})", unlabeled.Count, CancellationToken.None);
            foreach (var rule in group)
            {
                foreach (var row in rows.Where(o => Keys(rule).Contains(o.Value, StringComparer.OrdinalIgnoreCase)))
                {
                    (rule.Labels ??= [])[row.Value] = row.Label;
                }
            }
        }
    }

    private static IEnumerable<string> Keys(QueryRule rule) => [.. new[] { rule.Value, rule.Value2 }.OfType<string>(), .. rule.Values ?? []];

    // the rows whose text has every word of the search; a pasted key is offered as it is, also when the set cannot be read
    private async Task<IReadOnlyList<QueryOption>> PickAsync(DataFilterReferenceDto reference, string? text, CancellationToken cancellationToken)
    {
        var words = (text ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var rows = await RowsAsync(reference, ODataFilter.And([.. words.Select(w => ODataFilter.Search(w, reference.Text))]), 50, cancellationToken);
        return Guid.TryParse(text?.Trim(), out var key) && !rows.Any(r => string.Equals(r.Value, key.ToString(), StringComparison.OrdinalIgnoreCase))
            ? [.. rows, new QueryOption(key.ToString(), key.ToString())]
            : rows;
    }

    private async Task<IReadOnlyList<QueryOption>> RowsAsync(DataFilterReferenceDto reference, string? filter, int top, CancellationToken cancellationToken)
    {
        if (services.GetService(typeof(IODataClient)) is not IODataClient odata)
        {
            return [];
        }

        try
        {
            var query = new ODataQuery
            {
                Filter = filter,
                Select = string.Join(',', [reference.Key, .. reference.Text]),
                OrderBy = string.Join(',', reference.Text),
                Top = top,
                Count = false,
            };
            var page = await odata.QueryAsync<JsonElement>(reference.EntitySet, query, cancellationToken);
            return [.. page.Items.Select(row => new QueryOption(
                row.GetProperty(reference.Key).ToString(),
                string.Join(' ', reference.Text.Select(t => row.TryGetProperty(t, out var value) && value.ValueKind != JsonValueKind.Null ? value.ToString() : null).OfType<string>())
                    is { Length: > 0 } label ? label : row.GetProperty(reference.Key).ToString()))];
        }
        catch (Exception exception) when (exception is ApiException or HttpRequestException or JsonException or KeyNotFoundException)
        {
            // the set is not readable for this user: keys stay as they are, a pasted one can still be picked
            logger.LogDebug(exception, "Rows of {Set} for a filter key not read", reference.EntitySet);
            return [];
        }
    }
}
