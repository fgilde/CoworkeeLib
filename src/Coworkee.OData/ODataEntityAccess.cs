using Coworkee.Application.Authorization;
using Coworkee.Application.Groups;
using Coworkee.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OData.Edm;
using Nextended.Web.OData;

namespace Coworkee.OData;

/// <summary>The rows of a registered entity set the current user may read, as its OData list returns them.</summary>
public static class ODataEntityAccess
{
    public static async Task<bool> IsGrantedAsync(IServiceProvider services, Type entityType, CancellationToken cancellationToken) =>
        services.GetRequiredService<ODataEntityRegistry>().Find(entityType)?.Permission is not { } permission
        || await services.GetRequiredService<IPermissionChecker>().IsGrantedAsync(permission, cancellationToken);

    /// <summary>
    /// The properties of the set protected with HideUnless whose permission the current user lacks, hidden ones the EDM keeps (a shared base type),
    /// and computed properties without their permission.
    /// </summary>
    public static async Task<IReadOnlySet<string>> DeniedPropertiesAsync(IServiceProvider services, Type entityType, CancellationToken cancellationToken)
    {
        var denied = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        _ = services.GetService<IEdmModel>(); // building it finds the hidden properties a shared base type keeps
        var registry = services.GetRequiredService<ODataEntityRegistry>();
        if (registry.Find(entityType) is { } retired && registry.FindSet(entityType) is null)
        {
            // the type of a set that was replaced or removed: the models built since do not take its hidden properties out (a navigation of
            // another set may still reach the type), so they are denied to everyone
            denied.UnionWith(retired.HiddenProperties);
        }

        if (registry.Find(entityType) is { HasDenials: true } registration)
        {
            denied.UnionWith(registration.SharedHidden);
            foreach (var (name, permission) in registration.ProtectedProperties)
            {
                if (!await services.GetRequiredService<IPermissionChecker>().IsGrantedAsync(permission, cancellationToken))
                {
                    denied.Add(name);
                }
            }
        }

        foreach (var property in services.GetService<Computed.ODataComputedProperties>()?.Of(entityType).Where(p => p.Permission is not null) ?? [])
        {
            if (!await services.GetRequiredService<IPermissionChecker>().IsGrantedAsync(property.Permission!, cancellationToken))
            {
                denied.Add(property.Name);
            }
        }

        return denied;
    }

    /// <summary>
    /// The columns of <paramref name="entityType"/> the current user may read, under their names in <paramref name="model"/> (a route may rename
    /// them): its primitive and enum properties, as <c>$select</c> takes them, without the denied ones (compared by CLR name).
    /// </summary>
    public static async Task<IReadOnlyList<string>> ReadableColumnsAsync(IServiceProvider services, Type entityType, IEdmModel model, CancellationToken cancellationToken) =>
        [.. Transfer.DataExport.Columns(entityType, model, await DeniedPropertiesAsync(services, entityType, cancellationToken)).Select(c => c.Name)];

    internal const string DeniedItem = "coworkee:odata:denied-properties";

    /// <summary>
    /// The denied properties of every set, by EDM type name, for the guard and the serializer of the request. A type whose set was removed at
    /// runtime keeps its entry: a navigation of another set may still reach it, and a request routed before the removal still reads it.
    /// </summary>
    /// <param name="requested">
    /// The type the request reads. When its set has another type by now (replaced at runtime, same EDM name) or none (removed), the entry of that
    /// name is the one of this type: the request keeps the rules of the set it was routed to.
    /// </param>
    internal static async Task<Dictionary<string, IReadOnlySet<string>>> DeniedByTypeAsync(IServiceProvider services, CancellationToken cancellationToken, Type? requested = null)
    {
        var registry = services.GetRequiredService<ODataEntityRegistry>();
        var denied = new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal);
        var named = new HashSet<string>(StringComparer.Ordinal);
        var types = registry.Entities.Select(e => e.EntityType);
        if (requested is not null && registry.FindSet(requested) is null)
        {
            types = types.Prepend(requested);
        }

        // the first type of a name wins: the requested one, the sets' own, then the latest a replaced or removed set had
        foreach (var type in types.Concat(registry.Retired.Reverse().Select(r => r.EntityType)))
        {
            if (named.Add(type.FullName!) && await DeniedPropertiesAsync(services, type, cancellationToken) is { Count: > 0 } names)
            {
                denied[type.FullName!] = names;
            }
        }

        return denied;
    }

    /// <param name="withDeleted">Keeps soft deleted rows, so a sync can tell clients what vanished.</param>
    /// <remarks>Access instead of listing: call it inside <c>using (GroupScope.Unnarrowed())</c>, then the user's group selection does not narrow the rows.</remarks>
    public static async Task<IQueryable<TEntity>> VisibleAsync<TEntity>(IServiceProvider services, CancellationToken cancellationToken, bool withDeleted = false)
        where TEntity : class
    {
        var query = services.DbContextFor(typeof(TEntity)).Set<TEntity>().AsNoTracking();
        if (withDeleted)
        {
            query = query.IgnoreQueryFilters([CoworkeeDbContext.SoftDeleteFilter]);
        }

        foreach (var filter in Filters<TEntity>(services))
        {
            query = await filter.ApplyAsync(query, cancellationToken);
        }

        ODataNavigationScope.Root(query.Expression);
        return query;
    }

    /// <summary>
    /// The row filters of a set in the order they apply: the app's first, the data filters last, so they narrow what the app's filters leave (some set a
    /// scope the data filters read, some are more than a Where).
    /// </summary>
    internal static IEnumerable<IODataEntityFilter<TEntity>> Filters<TEntity>(IServiceProvider services)
        where TEntity : class =>
        services.GetServices<IODataEntityFilter<TEntity>>().OrderBy(f => f is DataFilters.DataFilterEntityFilter<TEntity>);

    /// <summary>
    /// $search over the string properties of the set the user may read (Nextended's default is every string property, an ISearchable entity
    /// names its own, also computed or through navigations; the fields of AddGlobalSearch otherwise): a field is left out when any member it reads is hidden, or listed by
    /// <paramref name="denied"/> for the type it is read from (<see cref="DeniedByTypeAsync"/>), or reached through a navigation whose target
    /// the <paramref name="scope"/> narrows. So a search is no oracle on what the user may not read.
    /// </summary>
    internal static async Task<IQueryable<TEntity>> SearchAsync<TEntity>(
        IServiceProvider services, IQueryable<TEntity> rows, string? text, IReadOnlyDictionary<string, IReadOnlySet<string>> denied, ODataNavigationScope scope,
        CancellationToken cancellationToken)
        where TEntity : class
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return rows;
        }

        var fields = await ReadableAsync(services, services.GetRequiredService<ODataEntityRegistry>().SearchFields<TEntity>(), denied, scope, cancellationToken);
        return Nextended.EF.QueryableExtensions.WhereContains(rows, text, [.. fields]);
    }

    /// <summary>
    /// The declared search fields of the set (<see cref="ODataEntityRegistry.DeclaredSearchFields{TEntity}"/>) the user may read, as OData paths for the
    /// filter of a data table's search box (<c>Brand/Name</c>); a field that is no property path (a concatenation, a method call) is left out.
    /// </summary>
    internal static async Task<IReadOnlyList<string>> SearchPathsAsync<TEntity>(IServiceProvider services, CancellationToken cancellationToken)
        where TEntity : class
    {
        if (services.GetRequiredService<ODataEntityRegistry>().DeclaredSearchFields<TEntity>() is not { } declared)
        {
            return [];
        }

        var readable = await ReadableAsync(services, declared, await DeniedByTypeAsync(services, cancellationToken, typeof(TEntity)), ODataNavigationScope.For(services, typeof(TEntity)), cancellationToken);
        return [.. readable.Select(PathOf).OfType<string>()];
    }

    /// <summary>The OData path of a field that reads properties only (<c>p =&gt; p.Brand!.Name</c> is <c>Brand/Name</c>), else null.</summary>
    internal static string? PathOf(System.Linq.Expressions.LambdaExpression field)
    {
        var names = new List<string>();
        var node = field.Body;
        while (node is System.Linq.Expressions.MemberExpression { Member: System.Reflection.PropertyInfo } member)
        {
            names.Insert(0, member.Member.Name);
            node = member.Expression;
        }

        return node == field.Parameters[0] && names.Count > 0 ? string.Join('/', names) : null;
    }

    private static async Task<List<System.Linq.Expressions.Expression<Func<TEntity, string?>>>> ReadableAsync<TEntity>(IServiceProvider services,
        IEnumerable<System.Linq.Expressions.Expression<Func<TEntity, string?>>> candidates, IReadOnlyDictionary<string, IReadOnlySet<string>> denied, ODataNavigationScope scope,
        CancellationToken cancellationToken)
        where TEntity : class
    {
        var registry = services.GetRequiredService<ODataEntityRegistry>();

        // a member read from a type: hidden or denied on the type itself (also one whose set was replaced or removed since the request was
        // routed: registry.Find keeps its registration, and denied has it under its own name), or on any set of its bases or derived types
        // (the row may be one of them)
        bool Hidden(Type type, string name) =>
            (denied.TryGetValue(type.FullName!, out var own) && own.Contains(name))
            || registry.Entities.Append(registry.Find(type)).OfType<ODataEntityRegistration>()
                .Where(e => e.EntityType.IsAssignableTo(type) || type.IsAssignableTo(e.EntityType))
                .Any(e => e.HiddenProperties.Contains(name) || (denied.TryGetValue(e.EntityType.FullName!, out var names) && names.Contains(name)));

        var fields = new List<System.Linq.Expressions.Expression<Func<TEntity, string?>>>();
        foreach (var field in candidates)
        {
            var members = new Members();
            members.Visit(field.Body);
            if (members.Found.Any(m => Hidden(m.Expression!.Type, m.Member.Name)))
            {
                continue;
            }

            await scope.PrepareAsync(field.Body, cancellationToken);
            if (!scope.Narrows(field.Body))
            {
                fields.Add(field);
            }
        }

        return fields;
    }

    // every member a search field reads: concatenations, method calls and coalesces included
    private sealed class Members : System.Linq.Expressions.ExpressionVisitor
    {
        public List<System.Linq.Expressions.MemberExpression> Found { get; } = [];

        protected override System.Linq.Expressions.Expression VisitMember(System.Linq.Expressions.MemberExpression node)
        {
            if (node.Expression is not null)
            {
                Found.Add(node);
            }

            return base.VisitMember(node);
        }
    }

    /// <summary>Whether the query names parameter aliases (<c>@a=Size</c>): OData binds them inside the options, past the checks that read the options' text.</summary>
    internal static bool HasAliases(IQueryCollection query) => query.Keys.Any(k => k.Trim().StartsWith('@'));

    /// <summary>Refuses an entity without a Guid <c>Id</c> (e.g. a set keyed with <c>Key(...)</c>) for a feature that addresses rows by it.</summary>
    public static void RequireGuidId<TEntity>(string feature)
    {
        if (typeof(TEntity).GetProperty("Id")?.PropertyType != typeof(Guid))
        {
            throw new InvalidOperationException($"{feature} needs a Guid Id property on {typeof(TEntity).Name}; entities keyed otherwise cannot use it.");
        }
    }

    /// <summary>
    /// The ids of the rows the current user may open (guards: attachments, social, children), whatever groups he selected and as a key read of the data
    /// filters (<see cref="DataFilters.DataFilterScope.ByKey"/>): through the
    /// entity's registered set (null without the set's permission), without a set (or without the OData module) every row the app's DbContext
    /// shows, so tenant and soft delete filters apply. An entity of an external DbContext needs its set: without one nobody may open its rows.
    /// </summary>
    public static Task<IQueryable<Guid>?> VisibleIdsAsync<TEntity>(IServiceProvider services, CancellationToken cancellationToken)
        where TEntity : class => VisibleIdsAsync<TEntity>(services, byKey: true, cancellationToken);

    /// <inheritdoc cref="VisibleIdsAsync{TEntity}(IServiceProvider, CancellationToken)"/>
    /// <param name="byKey">False for a list of the ids (tag counts, "rows with tag X"): every data filter applies, also those that skip details.</param>
    public static async Task<IQueryable<Guid>?> VisibleIdsAsync<TEntity>(IServiceProvider services, bool byKey, CancellationToken cancellationToken)
        where TEntity : class
    {
        RequireGuidId<TEntity>("Opening rows by id");
        if (services.GetService<ODataEntityRegistry>()?.Find(typeof(TEntity)) is null)
        {
            return services.DbContextFor(typeof(TEntity)) is CoworkeeDbContext db ? db.Set<TEntity>().Select(e => EF.Property<Guid>(e, "Id")) : null;
        }

        using var unnarrowed = GroupScope.Unnarrowed();
        using var details = byKey ? DataFilters.DataFilterScope.ByKey() : null;
        return await IsGrantedAsync(services, typeof(TEntity), cancellationToken)
            ? (await VisibleAsync<TEntity>(services, cancellationToken)).Select(e => EF.Property<Guid>(e, "Id"))
            : null;
    }

    /// <summary>
    /// The rows of a set the current user may see, each with the text that stands for it: the first of the set's search fields (the declared
    /// ones, else every string property) the user may read that has a value. For pickers and for the titles of keys that are no navigation
    /// (a reference into another database context). Empty without the set's permission, for an entity that is no set, or without a Guid <c>Id</c>.
    /// </summary>
    /// <param name="ids">Only these rows, read by key (whatever groups the user selected); null or empty: a list, narrowed by <paramref name="search"/>.</param>
    public static async Task<IReadOnlyList<KeyValuePair<Guid, string>>> TitlesAsync<TEntity>(
        IServiceProvider services, IReadOnlyCollection<Guid>? ids, string? search, int top, CancellationToken cancellationToken)
        where TEntity : class
    {
        var registry = services.GetRequiredService<ODataEntityRegistry>();
        if (typeof(TEntity).GetProperty("Id") is not { } id || id.PropertyType != typeof(Guid) || registry.FindSet(typeof(TEntity)) is null
            || !await IsGrantedAsync(services, typeof(TEntity), cancellationToken))
        {
            return [];
        }

        var byKey = ids is { Count: > 0 };
        using var unnarrowed = byKey ? GroupScope.Unnarrowed() : null;
        using var details = byKey ? DataFilters.DataFilterScope.ByKey() : null;
        var rows = await VisibleAsync<TEntity>(services, cancellationToken);
        // a property of the row itself: the rows are read as they are, a field through a navigation would need its target loaded
        var fields = (await ReadableAsync(services, registry.SearchFields<TEntity>(), await DeniedByTypeAsync(services, cancellationToken, typeof(TEntity)),
                ODataNavigationScope.For(services, typeof(TEntity)), cancellationToken))
            .Where(f => f.Body is System.Linq.Expressions.MemberExpression member && member.Expression == f.Parameters[0]).ToList();
        if (fields.Count == 0)
        {
            return [];
        }

        if (byKey)
        {
            rows = rows.Where(e => ids!.Contains(EF.Property<Guid>(e, "Id")));
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            rows = Nextended.EF.QueryableExtensions.WhereContains(rows, search, [.. fields]);
        }

        // ponytail: whole rows for one text each; a projection of the readable fields when a set with wide rows is looked up often
        var read = fields.ConvertAll(f => f.Compile());
        return [.. (await rows.OrderBy(fields[0]).Take(top).ToListAsync(cancellationToken))
            .Select(row => KeyValuePair.Create((Guid)id.GetValue(row)!, read.Select(r => r(row)).FirstOrDefault(text => !string.IsNullOrWhiteSpace(text)) ?? string.Empty))];
    }

    /// <summary>
    /// Visible rows narrowed by an OData $filter, parsed against the EDM: hidden properties, unknown names and computed or protected properties
    /// without their permission fail with an ODataException. Navigations in the filter see only the rows of their target the user may see.
    /// </summary>
    /// <param name="scope">The navigation scope of the caller, to check each target once per request; a new one without it.</param>
    public static async Task<IQueryable<TEntity>> FilteredAsync<TEntity>(IServiceProvider services, string? filter, CancellationToken cancellationToken, ODataNavigationScope? scope = null)
        where TEntity : class
    {
        var visible = await VisibleAsync<TEntity>(services, cancellationToken);
        if (ODataQueryGuard.Denies(services, typeof(TEntity), filter, await DeniedByTypeAsync(services, cancellationToken, typeof(TEntity))))
        {
            throw new Microsoft.OData.ODataException("The filter names a property the user may not read.");
        }

        if (string.IsNullOrWhiteSpace(filter))
        {
            return visible;
        }

        var options = ODataQueryGuard.Request(services, QueryString.Create("$filter", filter)).ODataQueryOptions<TEntity>(services.GetRequiredService<IEdmModel>());
        ODataLimits.Check(options, services);
        var filtered = visible.ApplyODataFilter(options);
        return await (scope ?? ODataNavigationScope.For(services, typeof(TEntity))).ApplyAsync(filtered, cancellationToken);
    }
}
