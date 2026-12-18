using System.Linq.Dynamic.Core;
using System.Reflection;
using System.Text.Json;
using Coworkee.Contracts.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.OData.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Nextended.Core.Facets;
using Nextended.Web.OData;

namespace Coworkee.OData;

/// <summary>
/// The facets of a page as <see cref="FacetGroupDto"/>s. With a <see cref="FacetContextDto"/> a group with a choice counts on the rows of
/// every other choice but its own (disjunctive), so "any of" groups keep their alternatives; "all of" groups count with their choice.
/// </summary>
internal static class FacetResponse
{
    public static async Task<List<FacetGroupDto>> BuildAsync<T>(HttpContext http, IQueryable<T> visible, IQueryable<T> filtered, CancellationToken cancellationToken)
        where T : class
    {
        var services = http.RequestServices;
        var limits = services.GetRequiredService<IOptions<CoworkeeODataOptions>>().Value;
        // one exact count decides both limits: a TOP n read or count of a set with fewer rows plans for n rows found early (a row goal) and may scan
        // every row of the table to find them (28 s instead of 4 s for 12,000 of 1.2 million rows on SQL Server)
        var registry = services.GetRequiredService<ODataEntityRegistry>();
        var set = registry.Find(typeof(T));
        var max = set?.MaxFacetRows ?? limits.MaxFacetRows;
        long? size = max > 0 || limits.FacetRowLimit > 0
            ? await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.LongCountAsync(filtered, cancellationToken)
            : null;
        int? sample = null;
        // a local copy asks for every row's facets; read in memory (FacetRowLimit) they stay affordable, beyond that the cap holds for everyone
        var allRows = http.Request.Headers[FacetGroupDto.AllRowsHeader] == "true" && limits.FacetRowLimit > 0 && size <= limits.FacetRowLimit;
        if (max > 0 && size > max && !allRows)
        {
            // the global cap leaves the facets out; a set's own cap counts them on its first rows by key (a TOP n of the key index, not a sort of all)
            if (set?.MaxFacetRows is null)
            {
                return [];
            }

            sample = max;
            filtered = First(filtered, set.Key, max);
        }
        var context = FacetContextDto.Decode(http.Request.Headers[FacetContextDto.Header]);
        var denied = http.Items[ODataEntityAccess.DeniedItem] is Dictionary<string, IReadOnlySet<string>> byType
            ? byType.GetValueOrDefault(typeof(T).FullName!) ?? new HashSet<string>()
            : await ODataEntityAccess.DeniedPropertiesAsync(services, typeof(T), cancellationToken);

        var scoped = await ScopedAsync(http, filtered, cancellationToken);
        var prepared = Paths(typeof(T));
        // the groups as the builder declares them, without its counts: FacetCounts counts only the groups the user gets (its date presets never reached him)
        var declared = await services.GetRequiredService<IFacetBuilder>().WithOptions(new FacetBuilderOptions { BuildLiterals = true, ComputeDynamicLists = false })
            .BuildAsync(scoped, cancellationToken);
        var groups = new List<(FacetGroup Group, bool Own)>();
        foreach (var facet in declared.Where(f => !denied.Contains(f.Field)))
        {
            if (Checked(facet, prepared) && !await RefusedAsync(visible, facet, http, cancellationToken))
            {
                groups.Add((facet, context is not null && context.Groups.ContainsKey(facet.Key) && context.Combines?.GetValueOrDefault(facet.Key) != FacetCombine.All));
            }
        }

        var computed = services.GetRequiredService<Computed.ODataComputedProperties>().Of(typeof(T)).Where(p => p.Facet is not null && !denied.Contains(p.Name))
            .Select(p => (Property: p, Own: context is not null && context.Groups.ContainsKey(p.Name))).ToList();

        // a bounded set counts the groups of the row's own members in memory; the others, and all of a larger set, count in the database
        var read = (sample ?? size) > limits.FacetRowLimit ? null : await FacetCounts.ReadAsync(http, filtered, [.. groups.Where(g => !g.Own).Select(g => g.Group)], [.. computed.Where(c => !c.Own).Select(c => c.Property)],
            cancellationToken);
        await FacetCounts.FromDatabaseAsync(scoped, [.. groups.Where(g => !g.Own && FacetCounts.IsList(g.Group) && read?.Lists.Contains(g.Group) != true).Select(g => g.Group)],
            cancellationToken);

        var result = new List<FacetGroupDto>(groups.Count + computed.Count);
        foreach (var (facet, own) in groups)
        {
            var rows = own ? ScopedQueryProvider.Wrap(Sampled(await FilterAsync(visible, context!.Without(facet.Key), http, cancellationToken), set, sample), ScopeOf<T>(http)) : scoped;
            if (own && FacetCounts.IsList(facet))
            {
                await FacetCounts.FromDatabaseAsync(rows, [facet], cancellationToken);
            }

            var dto = FacetDtos.From(facet, typeof(T), registry);
            if (dto.ValueKind is FacetValueKind.Number or FacetValueKind.Date && FacetCounts.IsRange(facet))
            {
                var property = typeof(T).GetProperty(facet.Field, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
                dto = await FacetRanges.AddAsync(dto, read?.Ranges.Contains(facet) == true ? read.Rows : rows,
                    property is null ? 12 : registry.FacetBehavior(typeof(T), property)?.Buckets ?? 12, cancellationToken);
            }

            result.Add(dto);
        }

        foreach (var (property, own) in computed)
        {
            result.Add(!own && read?.Computed.GetValueOrDefault(property.Name) is { } counts
                ? ComputedGroup(property, counts)
                : await ComputedAsync(property, own ? Sampled(await FilterAsync(visible, context!.Without(property.Name), http, cancellationToken), set, sample) : filtered, http, cancellationToken));
        }

        if (sample is { } counted)
        {
            result = [.. result.Select(g => g with { SampleRows = counted, TotalRows = size })];
        }

        // the facets are built in CLR names; a route that renames properties gets its own names, which its filters understand
        return services.GetRequiredService<ODataRoutes>().Find(http.ODataFeature().RoutePrefix) is { RenamesProperties: true } route
            ? ODataNames.ToRoute(result, ODataPipeline.Model(http.Request), typeof(T))
            : result;
    }

    private static IQueryable<T> First<T>(IQueryable<T> rows, string key, int count) => rows.OrderBy(key).Take(count);

    // the rows of a chosen group's counts come from the same sample as the others
    private static IQueryable<T> Sampled<T>(IQueryable<T> rows, ODataEntityRegistration? set, int? sample) =>
        sample is { } count && set is not null ? First(rows, set.Key, count) : rows;

    // ponytail: one count per option for a chosen group or a set above the facet row limit; fine for the handful of workflow states
    private static async Task<FacetGroupDto> ComputedAsync<T>(Computed.ODataComputedProperty property, IQueryable<T> rows, HttpContext http, CancellationToken cancellationToken)
        where T : class
    {
        var counts = new List<int>();
        foreach (var option in property.Facet!.Options)
        {
            counts.Add(await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.CountAsync(await FilterAsync(rows, option.OData, http, cancellationToken, clrNames: true), cancellationToken));
        }

        return ComputedGroup(property, [.. counts]);
    }

    private static FacetGroupDto ComputedGroup(Computed.ODataComputedProperty property, int[] counts)
    {
        var options = property.Facet!.Options.Select((option, i) => new FacetOptionDto(JsonSerializer.SerializeToElement(option.Value), option.Label, counts[i] > 0, counts[i], option.OData)
        {
            Meta = option.Color is null ? null : new Dictionary<string, string> { ["color"] = option.Color },
        }).ToList();
        return new FacetGroupDto(property.Name, property.Facet.Label, property.Name, FacetKind.CheckboxList, FacetOperator.Or, options, true, int.MaxValue)
        {
            ValuePath = property.Name,
            ValueKind = FacetValueKind.Enum,
            Combine = FacetCombine.Any,
        };
    }

    /// <summary>
    /// The rows for the facet builder: the navigations it reads (value and label paths, the choices of other groups) show only the rows their
    /// target's set lists for the user. A row whose target is hidden has no value there, as <c>$expand</c> shows null: it is left out of the
    /// group, and a label read through a hidden target shows the key.
    /// </summary>
    internal static async Task<IQueryable<T>> ScopedAsync<T>(HttpContext http, IQueryable<T> rows, CancellationToken cancellationToken)
        where T : class
    {
        var scope = ScopeOf<T>(http);
        foreach (var path in Paths(typeof(T)).Order(StringComparer.Ordinal))
        {
            await scope.PrepareAsync(rows.Select($"it.{path}").Expression, cancellationToken);
        }

        return ScopedQueryProvider.Wrap(rows, scope);
    }

    /// <summary>The value and label paths of the facets of a type as the facet builder reads them (attributes and code registrations), in Dynamic LINQ form without "it.".</summary>
    internal static HashSet<string> Paths(Type entityType) => FacetRegistry.GetFacets(entityType)
        .SelectMany(f => new[] { string.IsNullOrWhiteSpace(f.Facet.ValuePath) ? f.Property.Name : f.Facet.ValuePath, string.IsNullOrWhiteSpace(f.Facet.LabelPath) ? null : f.Facet.LabelPath })
        .OfType<string>()
        .Select(Normalize)
        .ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// Whether the scope checked the paths of a group before the builder ran (<see cref="Paths"/>). The builder's query shows no rows of a target nobody checked,
    /// so a group it got elsewhere would count wrongly: it is left out instead of failing the request.
    /// </summary>
    internal static bool Checked(FacetGroup facet, IReadOnlySet<string> paths) =>
        paths.Contains(Normalize(facet.ValuePath ?? facet.Field)) && (facet.LabelPath is not { } label || paths.Contains(Normalize(label)));

    private static string Normalize(string path)
    {
        var dotted = path.Replace('/', '.');
        return dotted.StartsWith("it.", StringComparison.Ordinal) ? dotted[3..] : dotted;
    }

    /// <summary>
    /// Whether the user may not have a facet: its value or label path reads a member denied to him (also one of the row itself other than the facet's
    /// property, or one behind a navigation), or a path the checks cannot parse (a label that is an expression); or its value goes through a navigation
    /// into a set he may not read or whose row filters do more than <c>Where</c> (they cannot apply inside this query). Such a group is left out. Targets
    /// with row filters stay: the builder counted their visible rows only (<see cref="ScopedAsync{T}"/>).
    /// </summary>
    private static async Task<bool> RefusedAsync<T>(IQueryable<T> rows, FacetGroup facet, HttpContext http, CancellationToken cancellationToken)
        where T : class
    {
        var denied = http.Items[ODataEntityAccess.DeniedItem] as Dictionary<string, IReadOnlySet<string>> ?? await ODataEntityAccess.DeniedByTypeAsync(http.RequestServices, cancellationToken, typeof(T));
        // facet paths are CLR names: read with the default model of the sets the request was routed by, not with the model of a change since
        var model = ODataModels.DefaultOf(ODataPipeline.Model(http.Request));
        foreach (var read in new[] { facet.ValuePath ?? facet.Field, facet.LabelPath }.OfType<string>())
        {
            try
            {
                if (ODataQueryGuard.Denies(http.RequestServices, typeof(T), $"{Normalize(read).Replace('.', '/')} ne null", denied, null, model))
                {
                    return true;
                }
            }
            catch (Exception exception) when (exception is Microsoft.OData.ODataException or ArgumentException)
            {
                // ArgumentException: a model without the type; what cannot be checked is left out
                return true;
            }
        }

        var path = Normalize(facet.ValuePath ?? facet.Field);
        if (!path.Contains('.'))
        {
            return false;
        }

        var value = rows.Select($"it.{path}");
        var scope = ScopeOf<T>(http);
        await scope.PrepareAsync(value.Expression, cancellationToken);
        return scope.Refuses(value.Expression);
    }

    /// <summary>Refuses a facet whose value path starts with a collection navigation (<c>it.Lines.Id</c>): the facet builder cannot group by it.</summary>
    internal static void RefuseCollectionPaths(Type entityType)
    {
        foreach (var (property, facet) in FacetRegistry.GetFacets(entityType).Where(f => !string.IsNullOrWhiteSpace(f.Facet.ValuePath)))
        {
            var path = facet.ValuePath!.Replace('/', '.');
            var first = (path.StartsWith("it.", StringComparison.Ordinal) ? path[3..] : path).Split('.')[0];
            if (entityType.GetProperty(first, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase)?.PropertyType is { } type
                && type != typeof(string) && typeof(System.Collections.IEnumerable).IsAssignableFrom(type))
            {
                throw new InvalidOperationException(
                    $"The facet {entityType.Name}.{property.Name} reads {facet.ValuePath} through the collection {first}; a facet value must be a single value of the row or of a reference.");
            }
        }
    }

    private static ODataNavigationScope ScopeOf<T>(HttpContext http) =>
        http.Items[ScopedEnableQueryAttribute.ScopeItem] as ODataNavigationScope ?? ODataNavigationScope.For(http.RequestServices, typeof(T));

    /// <summary>
    /// The rows matching an OData $filter, read the way the entity set's own list reads it, navigations included: a client's filter in the names of the
    /// request's route, one the app wrote (<paramref name="clrNames"/>) in CLR names.
    /// </summary>
    public static async Task<IQueryable<T>> FilterAsync<T>(IQueryable<T> rows, string? filter, HttpContext request, CancellationToken cancellationToken, bool clrNames = false)
        where T : class
    {
        if (string.IsNullOrWhiteSpace(filter))
        {
            return rows;
        }

        var services = request.RequestServices;
        var prefix = clrNames ? null : request.ODataFeature().RoutePrefix;
        // the models of the sets the request was routed by (its own, or their default model for CLR names): the route's current model is another one
        // once the sets changed at runtime
        var model = clrNames ? ODataModels.DefaultOf(ODataPipeline.Model(request.Request)) : ODataPipeline.Model(request.Request);
        var parsed = ODataQueryGuard.Request(services, QueryString.Create("$filter", filter), prefix).ODataQueryOptions<T>(model);
        ODataLimits.Check(parsed, services);
        return await ScopeOf<T>(request).ApplyAsync(rows.ApplyODataFilter(parsed), cancellationToken);
    }
}
