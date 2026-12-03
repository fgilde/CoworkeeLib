using Coworkee.Contracts.Query;
using Coworkee.OData.Query;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.OData.Query;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OData;
using Microsoft.OData.Edm;

namespace Coworkee.OData.DataFilters;

/// <summary>Reads a stored filter against the model of its set: when saving (refuse), when listing (report) and when applying it (<see cref="DataFilterResolver"/>).</summary>
internal static class DataFilterQueries
{
    /// <summary>How a filter becomes an expression, for applying it and for previewing it: no null checks of its own (EF gets plain comparisons).</summary>
    public static ODataQuerySettings ApplySettings() => new() { HandleNullPropagation = HandleNullPropagationOption.False };

    /// <summary>
    /// The query with every field in the spelling of the model's fields (<c>Brand/Name</c> becomes <c>Brand.Name</c>, as the editor offers it); deeper
    /// paths through single-valued navigations stay allowed. Saved this way, so the editor finds its fields again.
    /// </summary>
    /// <returns>The query as JSON, or the unchanged text when it is no query.</returns>
    public static string Normalize(IServiceProvider services, ODataEntityRegistration entity, string queryJson)
    {
        if (QueryJson.Deserialize(queryJson) is not { } query)
        {
            return queryJson;
        }

        try
        {
            Canonical(services.GetRequiredService<IEdmModel>(), entity.EntitySet, query);
            return QueryJson.Serialize(query);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // malformed in a way Parse reports
            return queryJson;
        }
    }

    /// <returns>What is wrong with the filter, or <c>null</c> when it parses.</returns>
    public static string? Problem(IServiceProvider services, ODataEntityRegistration entity, string queryJson) => Parse(services, entity, queryJson).Problem;

    /// <summary>The parsed <c>$filter</c> of a stored query, as of <paramref name="now"/> for relative dates.</summary>
    /// <returns>The filter (<c>null</c> when the query has no complete rule: it lets every row pass), or what is wrong with it.</returns>
    public static (FilterQueryOption? Filter, string? Problem) Parse(IServiceProvider services, ODataEntityRegistration entity, string queryJson, DateTimeOffset? now = null)
    {
        if (QueryJson.Deserialize(queryJson) is not { } query)
        {
            return (null, "The filter is not a query.");
        }

        // a stored or sent query may be malformed in ways the builder never writes (a null rule or value): a problem, never an exception
        try
        {
            var (fields, unknown) = Canonical(services.GetRequiredService<IEdmModel>(), entity.EntitySet, query);
            if (unknown is not null)
            {
                return (null, $"The filter names the unknown property '{unknown}' of {entity.EntitySet}.");
            }

            if (ODataQueryTranslator.ToFilter(query, fields, now) is not { } filter)
            {
                return (null, null);
            }

            var option = ODataQueryGuard.Options(services, entity.EntityType, QueryString.Create("$filter", filter)).Filter;
            _ = option?.FilterClause;
            return (option, null);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return (null, exception is ODataException or InvalidOperationException ? exception.Message : "The filter is not a valid query.");
        }
    }

    // the fields of the set, those the query names through deeper navigations added; every rule's field renamed to its field's name
    private static (List<QueryField> Fields, string? Unknown) Canonical(IEdmModel model, string entitySet, QueryGroup query)
    {
        var fields = EdmQueryFields.For(model, entitySet).ToList();
        var known = fields.ToDictionary(f => f.Name, StringComparer.OrdinalIgnoreCase);
        foreach (var rule in query.Rules().Where(r => !string.IsNullOrEmpty(r.Field) && !known.ContainsKey(r.Field)))
        {
            if (EdmQueryFields.Resolve(model, entitySet, rule.Field!) is not { } field)
            {
                return (fields, rule.Field);
            }

            if (known.TryAdd(field.Name, field))
            {
                fields.Add(field);
            }

            rule.Field = field.Name;
        }

        foreach (var rule in query.Rules().Where(r => !string.IsNullOrEmpty(r.Field)))
        {
            rule.Field = known[rule.Field!].Name;
        }

        return (fields, null);
    }
}
