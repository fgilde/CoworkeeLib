using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Coworkee.Application.GlobalSearch;
using Coworkee.Contracts.Search;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;

namespace Coworkee.OData.GlobalSearch;

/// <summary>
/// Searches the rows of an OData set the user may read (<see cref="ODataEntityAccess.VisibleAsync{TEntity}"/>) in two rounds: values that start
/// with the text (or the record with a typed id) come at once, values that contain every word follow. Lead fields (<see cref="ODataSearchOptions{T}.LeadFields"/>),
/// when their condition holds, run both rounds alone before the search fields.
/// </summary>
internal sealed class ODataSearchProvider<T> : IGlobalSearchProvider
    where T : class
{
    private const int MaxThumbnailLength = 32 * 1024;
    private static readonly MethodInfo ToLower = typeof(string).GetMethod(nameof(string.ToLower), Type.EmptyTypes)!;
    private static readonly MethodInfo StartsWith = typeof(string).GetMethod(nameof(string.StartsWith), [typeof(string)])!;
    private static readonly MethodInfo Contains = typeof(string).GetMethod(nameof(string.Contains), [typeof(string)])!;

    private readonly ODataEntityRegistry _registry;
    private readonly ODataSearchOptions<T> _options;
    private readonly PropertyInfo _id;
    private readonly Lazy<GlobalSearchLocalDto?> _local;

    public ODataSearchProvider(ODataEntityRegistry registry, ODataSearchOptions<T> options)
    {
        _registry = registry;
        _options = options;
        _id = typeof(T).GetProperty(Registration.Key) ?? throw new InvalidOperationException($"{typeof(T).Name} needs a {Registration.Key} property for the global search.");
        var hidden = options.SearchFields.Concat(options.LeadSearchFields).Select(MemberName).Intersect(Registration.HiddenProperties).ToList();
        if (hidden.Count > 0)
        {
            throw new InvalidOperationException($"The global search of {Registration.EntitySet} searches the hidden properties {string.Join(", ", hidden)}.");
        }

        // a made-up row an entity refuses (a setter that checks, a type without an uninitialized state) leaves the set to the server
        _local = new Lazy<GlobalSearchLocalDto?>(() =>
        {
            try
            {
                return Describe();
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                return null;
            }
        });
    }

    public string Name => _options.ProviderName ?? Registration.EntitySet.ToLowerInvariant();

    public string Group => _options.GroupName ?? Registration.EntitySet;

    public string? Icon => _options.IconName;

    public string? Permission => Registration.Permission;

    public double Weight => _options.Boost;

    public GlobalSearchLocalDto? Local => _local.Value;

    private ODataEntityRegistration Registration =>
        _registry.Find(typeof(T)) ?? throw new InvalidOperationException($"{typeof(T).Name} is searched globally but not registered with AddODataEntity.");

    public async IAsyncEnumerable<GlobalSearchHit> SearchAsync(GlobalSearchQuery query, GlobalSearchContext context, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (await UnreadableAsync(context, cancellationToken) is not { } denied)
        {
            yield break;
        }

        var visible = await ODataEntityAccess.VisibleAsync<T>(context.Services, cancellationToken);
        var scope = ODataNavigationScope.For(context.Services, typeof(T));
        var fields = Enumerable.Range(0, _options.SearchFields.Count).Where(i => !denied.Contains(MemberName(_options.SearchFields[i]))).ToList();
        if (fields.Count == 0)
        {
            yield break;
        }

        var searched = fields.Select(i => _options.SearchFields[i]).ToList();
        if (query.Id is { } id)
        {
            if (_id.PropertyType == typeof(Guid))
            {
                foreach (var hit in await HitsAsync(scope, visible.Where(IdIs(id)), query, fields, searched[0], context.Limit, cancellationToken))
                {
                    yield return hit;
                }
            }

            yield break;
        }

        var lead = _options.LeadWhen is { } when && await when(context.Services, cancellationToken)
            ? _options.LeadSearchFields.Where(f => !denied.Contains(MemberName(f))).ToList()
            : [];
        var text = query.Text.ToLowerInvariant();
        var sent = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (on, anywhere) in Rounds(lead, searched, query.Exact))
        {
            var rows = anywhere
                ? query.Words.Aggregate(visible, (found, word) => found.Where(AnyField(on, value => Expression.Call(value, Contains, Parameter(word.ToLowerInvariant())))))
                : visible.Where(AnyField(on, value => query.Exact ? Expression.Equal(value, Parameter(text)) : Expression.Call(value, StartsWith, Parameter(text))));
            // ponytail: a later round reads the earlier rounds' rows again and drops them here; a NOT IN of their ids if limits grow
            var room = context.Limit - sent.Count;
            foreach (var hit in await HitsAsync(scope, rows, query, fields, on[0], context.Limit + sent.Count, cancellationToken))
            {
                if (room == 0)
                {
                    break;
                }

                if (sent.Add(hit.Id!))
                {
                    room--;
                    yield return hit;
                }
            }

            if (sent.Count >= context.Limit)
            {
                yield break;
            }
        }
    }

    // asked at every search, the provider may be older than the sets (ODataRuntime.ApplyAsync): null when no set has the type any more (a type
    // without a set is everybody's to read for the checks below), else what the user may not read with what the set hides now
    private async Task<IReadOnlySet<string>?> UnreadableAsync(GlobalSearchContext context, CancellationToken cancellationToken) =>
        _registry.FindSet(typeof(T)) is { } set
            ? new HashSet<string>([.. await ODataEntityAccess.DeniedPropertiesAsync(context.Services, typeof(T), cancellationToken), .. set.HiddenProperties], StringComparer.OrdinalIgnoreCase)
            : null;

    // the lead fields alone first (LeadFields), then every field; each exact or prefix first, then every word anywhere
    private static IEnumerable<(List<Expression<Func<T, string?>>> On, bool Anywhere)> Rounds(
        List<Expression<Func<T, string?>>> lead, List<Expression<Func<T, string?>>> searched, bool exact)
    {
        foreach (var on in lead.Count > 0 ? [lead, searched] : new[] { searched })
        {
            yield return (on, false);
            if (!exact)
            {
                yield return (on, true);
            }
        }
    }

    // every row the two rounds can find: a prefix of the text contains each of its words, so the second round's rows hold the first round's
    public async Task<long?> CountAsync(GlobalSearchQuery query, GlobalSearchContext context, CancellationToken cancellationToken)
    {
        if (await UnreadableAsync(context, cancellationToken) is not { } denied)
        {
            return 0;
        }

        var visible = await ODataEntityAccess.VisibleAsync<T>(context.Services, cancellationToken);
        var fields = Enumerable.Range(0, _options.SearchFields.Count).Where(i => !denied.Contains(MemberName(_options.SearchFields[i]))).ToList();
        if (fields.Count == 0)
        {
            return 0;
        }

        var searched = fields.Select(i => _options.SearchFields[i]).ToList();
        var rows = query.Id is { } id
            ? _id.PropertyType == typeof(Guid) ? visible.Where(IdIs(id)) : visible.Where(_ => false)
            : query.Exact
                ? visible.Where(AnyField(searched, value => Expression.Equal(value, Parameter(query.Text.ToLowerInvariant()))))
                : query.Words.Aggregate(visible, (found, word) =>
                    found.Where(AnyField(searched, value => Expression.Call(value, Contains, Parameter(word.ToLowerInvariant())))));
        var scoped = await ODataNavigationScope.For(context.Services, typeof(T)).ApplyAsync(rows, cancellationToken);
        return await scoped.LongCountAsync(cancellationToken);
    }

    // search fields may read through navigations: the scope keeps them to rows the user may see, and their values come from the query, so a
    // field through a navigation shows a hidden row's value neither in the match nor in the title
    private async Task<IEnumerable<GlobalSearchHit>> HitsAsync(
        ODataNavigationScope scope, IQueryable<T> rows, GlobalSearchQuery query, List<int> fields, Expression<Func<T, string?>> order, int take,
        CancellationToken cancellationToken)
    {
        var row = Expression.Parameter(typeof(T), "row");
        var values = Expression.NewArrayInit(typeof(string), fields.Select(i => ReplacingExpressionVisitor.Replace(_options.SearchFields[i].Parameters[0], row, _options.SearchFields[i].Body)));
        var found = rows.OrderBy(order).Take(take)
            .Select(Expression.Lambda<Func<T, Found>>(Expression.New(typeof(Found).GetConstructors()[0], row, values), row));
        return (await (await scope.ApplyAsync(found, cancellationToken)).ToListAsync(cancellationToken)).Select(f => Hit(f.Row, f.Values, query)).OrderByDescending(h => h.Score);
    }

    // fields the user may not read neither match nor show; title, subtitle, link and thumbnail functions see the row's own columns only
    private GlobalSearchHit Hit(T row, string?[] values, GlobalSearchQuery query)
    {
        var id = _id.GetValue(row)?.ToString();
        var title = _options.TitleOf?.Invoke(row) ?? values[0] ?? id ?? string.Empty;
        // the database compares in its own way (collation, LOWER); a row it found counts even when the culture here disagrees
        var match = query.Id is not null ? new SearchMatchResult(1, []) : SearchMatch.Best(query, title, values) ?? new SearchMatchResult(0.2, []);
        var thumbnail = _options.ThumbnailOf?.Invoke(row);
        return new GlobalSearchHit(Name, Group, title)
        {
            Subtitle = _options.SubtitleOf?.Invoke(row),
            Url = _options.UrlOf?.Invoke(row) ?? (_options.ListPage is { } page ? PageLink(page, Registration.EntitySet, title) : null),
            EntitySet = Registration.EntitySet,
            Id = id,
            Score = match.Score,
            Highlights = match.Highlights,
            Thumbnail = thumbnail?.Length <= MaxThumbnailLength ? thumbnail : null,
        };
    }

    /// <summary>The list page searched for <paramref name="title"/>, in the URL state of the client's data table (DataTableState).</summary>
    internal static string PageLink(string page, string entitySet, string title)
    {
        var state = JsonSerializer.SerializeToUtf8Bytes(new { search = title, facets = Array.Empty<object>(), hiddenColumns = Array.Empty<string>() });
        var encoded = Convert.ToBase64String(state).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return $"{page}{(page.Contains('?') ? '&' : '?')}{entitySet.ToLowerInvariant()}={encoded}";
    }

    // what a client needs to find the same hits in its local copy: the fields as OData paths, title and subtitle as one property each and the link as a
    // template, found by calling the functions on two made-up rows whose texts, ids and numbers differ. A function that reads anything else (a navigation,
    // a date, a computed property, an escaped text) rebuilds neither row, and the client leaves the set to the server.
    // ponytail: texts, Guids, ints and longs only; other values a link reads stay equal in both rows and would pass as constants, so none is set
    private GlobalSearchLocalDto? Describe()
    {
        var fields = _options.SearchFields.Select(ODataEntityAccess.PathOf).ToList();
        if (fields.Any(f => f is null))
        {
            return null;
        }

        var probes = new[] { Probe(0), Probe(1) };
        string? Rebuild(Func<T, string?> of)
        {
            var templates = new string?[probes.Length];
            for (var k = 0; k < probes.Length; k++)
            {
                try
                {
                    templates[k] = of(probes[k].Row);
                }
                catch (Exception)
                {
                    return null;
                }

                foreach (var (value, path) in probes[k].Markers.OrderByDescending(m => m.Value.Length))
                {
                    templates[k] = templates[k]?.Replace(value, "{" + path + "}", StringComparison.Ordinal);
                }
            }

            return templates[0] is { } template && template == templates[1] && !template.Contains(ProbeText, StringComparison.Ordinal) ? template : null;
        }

        string? Field(Func<T, string?> of) => Rebuild(of) is ['{', .. var path, '}'] && !path.Contains('{') ? path : null;

        var title = _options.TitleOf is { } titleOf ? Field(titleOf) : fields[0];
        var subtitle = _options.SubtitleOf is { } subtitleOf ? Field(subtitleOf) : null;
        var url = _options.UrlOf is { } urlOf ? Rebuild(urlOf) : null;
        return title is null || (_options.SubtitleOf is not null && subtitle is null) || (_options.UrlOf is not null && url is null)
            ? null
            : new GlobalSearchLocalDto(Registration.EntitySet, fields!, title) { SubtitleField = subtitle, Url = url, Page = url is null ? _options.ListPage : null };
    }

    private const string ProbeText = "cw probe";

    private static (T Row, (string Value, string Path)[] Markers) Probe(int k)
    {
        var row = (T)RuntimeHelpers.GetUninitializedObject(typeof(T));
        var markers = new List<(string, string)>();
        var i = 0;
        foreach (var property in typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            i++;
            var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
            object? value = type == typeof(string) ? $"{ProbeText}{k}x{i}z"
                : type == typeof(Guid) ? new Guid(i, (short)k, 0x7c3, [1, 2, 3, 4, 5, 6, 7, 8])
                : type == typeof(int) ? 7_100_000 + (i * 10) + k
                : type == typeof(long) ? 7_100_000_000L + (i * 10) + k
                : null;
            if (value is not null && property.GetIndexParameters().Length == 0 && property.GetSetMethod(true) is { } setter)
            {
                setter.Invoke(row, [value]);
                markers.Add((Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture)!, property.Name));
            }
        }

        return (row, [.. markers]);
    }

    private static Expression<Func<T, bool>> AnyField(List<Expression<Func<T, string?>>> fields, Func<Expression, Expression> test)
    {
        var row = Expression.Parameter(typeof(T), "row");
        var body = fields
            .Select(field => test(Expression.Call(ReplacingExpressionVisitor.Replace(field.Parameters[0], row, field.Body), ToLower)))
            .Aggregate(Expression.OrElse);
        return Expression.Lambda<Func<T, bool>>(body, row);
    }

    // a member of a constant becomes a SQL parameter, a bare constant would be inlined into the statement
    private static MemberExpression Parameter(string value) => Expression.Property(Expression.Constant(new Text(value)), nameof(Text.Value));

    private Expression<Func<T, bool>> IdIs(Guid id)
    {
        var row = Expression.Parameter(typeof(T), "row");
        return Expression.Lambda<Func<T, bool>>(Expression.Equal(Expression.Property(row, _id), Expression.Constant(id)), row);
    }

    private static string MemberName(Expression<Func<T, string?>> field) =>
        (field.Body as MemberExpression)?.Member.Name ?? string.Empty;

    private sealed record Text(string Value);

    private sealed record Found(T Row, string?[] Values);
}
