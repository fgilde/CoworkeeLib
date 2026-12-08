using System.ComponentModel;
using System.Linq.Expressions;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Coworkee.Application.Groups;
using Coworkee.Contracts.Webhooks;
using Coworkee.Infrastructure.Persistence;
using Coworkee.OData;
using Coworkee.OData.DataFilters;
using Coworkee.ResponseFilters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Webhooks;

/// <summary>A webhook's filter of one set: the rules (query builder JSON) and when an update passes.</summary>
internal sealed record WebhookRowFilter(string Query, WebhookFilterMode Mode);

/// <summary>An entity as the current user reads it through its OData set: permission, row filters, hidden properties and response filters apply.</summary>
internal static class WebhookEntityData
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerOptions.Web) { ReferenceHandler = ReferenceHandler.IgnoreCycles };

    private static readonly MethodInfo LoadMethod = typeof(WebhookEntityData).GetMethod(nameof(LoadAsync), BindingFlags.NonPublic | BindingFlags.Static)!;

    /// <summary>
    /// The data to send, or null when the user may not see the entity or it does not pass <paramref name="filter"/>; a hard deleted entity is only its id.
    /// The filter is read as the user too: rows he may not read never pass, and a filter on a property he may not read lets nothing through.
    /// </summary>
    public static async Task<JsonNode?> ReadAsync(
        IServiceProvider services, ODataEntityRegistration set, WebhookEntityChanged change, WebhookRowFilter? filter, DateTimeOffset at, CancellationToken cancellationToken)
    {
        if (!await ODataEntityAccess.IsGrantedAsync(services, set.EntityType, cancellationToken))
        {
            return null;
        }

        var denied = await ODataEntityAccess.DeniedPropertiesAsync(services, set.EntityType, cancellationToken);
        if (filter is not null && await EntityQueryRules.UnreadableAsync(services, set, EntityQueryRules.FieldsOf(filter.Query), cancellationToken) is not null)
        {
            return null;
        }

        var (entity, send) = await (Task<(object?, bool)>)LoadMethod.MakeGenericMethod(set.EntityType).Invoke(null, [services, set, change, filter, at, cancellationToken])!;
        if (!send)
        {
            return null;
        }

        if (entity is null)
        {
            // ponytail: a hard delete leaves no row to check row filters against; the id alone goes to everyone with the set's permission
            return new JsonObject { ["id"] = change.Key };
        }

        var shaped = await ResponseFilterApplier.ApplyAsync(services, entity, Json, cancellationToken);
        var node = shaped as JsonNode ?? JsonSerializer.SerializeToNode(shaped, shaped!.GetType(), Json);
        return node is JsonObject data ? Keep(data, Columns(services, set, denied)) : node;
    }

    /// <summary>
    /// A link row added or removed: both rows as the user reads them now, under their names ({"group": ..., "user": ...}), or null when he may not read
    /// both, when one is gone, or when the first does not pass <paramref name="filter"/> (the filter of its set) in its current state.
    /// </summary>
    public static async Task<JsonNode?> ReadLinkAsync(
        IServiceProvider services, ODataEntityRegistration set, ODataEntityRegistration linkedSet, WebhookLinkChanged link, WebhookRowFilter? filter, DateTimeOffset at,
        CancellationToken cancellationToken)
    {
        if (await ReadAsync(services, set, new WebhookEntityChanged(set.EntitySet, link.Key, WebhookNames.Updated), filter, at, cancellationToken) is not { } row
            || await ReadAsync(services, linkedSet, new WebhookEntityChanged(linkedSet.EntitySet, link.LinkedKey, WebhookNames.Updated), null, at, cancellationToken) is not { } linked)
        {
            return null;
        }

        return new JsonObject { [link.Name] = row, [link.LinkedName] = linked };
    }

    private static readonly MethodInfo ExistsMethod = typeof(WebhookEntityData).GetMethod(nameof(ExistsTypedAsync), BindingFlags.NonPublic | BindingFlags.Static)!;

    /// <summary>Whether the row exists at all, whoever may read it (soft deleted rows count as existing): a row that does not was hard deleted.</summary>
    public static Task<bool> ExistsAsync(IServiceProvider services, ODataEntityRegistration set, string key, CancellationToken cancellationToken) =>
        (Task<bool>)ExistsMethod.MakeGenericMethod(set.EntityType).Invoke(null, [services, key, cancellationToken])!;

    private static Task<bool> ExistsTypedAsync<TEntity>(IServiceProvider services, string key, CancellationToken cancellationToken)
        where TEntity : class =>
        services.DbContextFor(typeof(TEntity)).Set<TEntity>().IgnoreQueryFilters().AnyAsync(KeyIs<TEntity>(key), cancellationToken);

    // the row and whether it goes out: created rows pass in their new state, updates in their new state (and, starting to match, not in the old one),
    // deleted rows in their last state; relative dates are read as of the change (at)
    private static async Task<(object?, bool)> LoadAsync<TEntity>(
        IServiceProvider services, ODataEntityRegistration set, WebhookEntityChanged change, WebhookRowFilter? filter, DateTimeOffset at, CancellationToken cancellationToken)
        where TEntity : class
    {
        using var unnarrowed = GroupScope.Unnarrowed();
        var visible = await ODataEntityAccess.VisibleAsync<TEntity>(services, cancellationToken, withDeleted: true);
        var rows = visible.Where(KeyIs<TEntity>(change.Key));
        Expression<Func<TEntity, bool>>? passes;
        try
        {
            passes = filter is null ? null : EntityQueryRules.Predicate<TEntity>(services, set, filter.Query, at);
        }
        catch (InvalidOperationException)
        {
            // a filter that no longer fits the model lets nothing through, as a broken data filter hides every row
            return (null, false);
        }

        if (passes is null)
        {
            var row = await rows.FirstOrDefaultAsync(cancellationToken);
            return (row, row is not null || change.Action == WebhookNames.Deleted);
        }

        // the values the change carries must hold every property the filter names of the row: one that could not be written lets nothing through
        var named = EntityQueryRules.FieldsOf(filter!.Query).Where(f => f.IndexOfAny(['.', '/']) < 0).ToList();
        bool Complete(IReadOnlyDictionary<string, JsonElement>? values) => values is null || named.All(n => values.Keys.Any(k => string.Equals(k, n, StringComparison.OrdinalIgnoreCase)));
        if (!Complete(change.After) || !Complete(change.Before))
        {
            return (null, false);
        }

        try
        {
            // the state the change left, not a later one the row may have by now
            var after = change.After is null ? passes : WithValues(passes, change.After);
            switch (change.Action)
            {
                case WebhookNames.Deleted:
                {
                    var row = await rows.FirstOrDefaultAsync(cancellationToken);
                    var before = change.Before is null ? passes : WithValues(passes, change.Before);
                    if (row is not null)
                    {
                        return (row, await rows.AnyAsync(before, cancellationToken));
                    }

                    // a hard deleted row is checked in memory, on its last values; the owner's row rules cannot be applied to them, so a set that
                    // narrows his rows sends no filtered deletes at all (they could tell him values of rows he may not see)
                    return (null, change.Before is not null && !Narrowed(services, visible) && Holds(before));
                }

                case WebhookNames.Updated:
                {
                    var row = await rows.Where(after).FirstOrDefaultAsync(cancellationToken);
                    if (row is null)
                    {
                        return (null, false);
                    }

                    // ponytail: a row a watch found has no old state, so "starts to match" acts like "the new state matches" for it
                    var matchedBefore = filter.Mode == WebhookFilterMode.StartsToMatch && change.Before is { } old
                        && await rows.AnyAsync(WithValues(passes, Merge(change.After, old)), cancellationToken);
                    return (row, !matchedBefore);
                }

                default:
                {
                    var row = await rows.Where(after).FirstOrDefaultAsync(cancellationToken);
                    return (row, row is not null);
                }
            }
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException or ArgumentException or FormatException)
        {
            // a stored value that does not fit the property (any more) lets nothing through
            return (null, false);
        }
    }

    // whether the owner's row filters or data filters narrow the set: his visible rows are more than a plain read of the set
    private static bool Narrowed<TEntity>(IServiceProvider services, IQueryable<TEntity> visible)
        where TEntity : class =>
        !ExpressionEqualityComparer.Instance.Equals(
            services.DbContextFor(typeof(TEntity)).Set<TEntity>().AsNoTracking().IgnoreQueryFilters([CoworkeeDbContext.SoftDeleteFilter]).Expression, visible.Expression);

    private static Expression<Func<TEntity, bool>> KeyIs<TEntity>(string key)
    {
        var id = typeof(TEntity).GetProperty("Id")!;
        var entity = Expression.Parameter(typeof(TEntity));
        return Expression.Lambda<Func<TEntity, bool>>(
            Expression.Equal(Expression.Property(entity, id), Expression.Constant(TypeDescriptor.GetConverter(id.PropertyType).ConvertFromInvariantString(key), id.PropertyType)), entity);
    }

    /// <summary>The filter with the row's own properties read from <paramref name="values"/> instead of the row: the old state, related rows as they are now.</summary>
    private static Expression<Func<TEntity, bool>> WithValues<TEntity>(Expression<Func<TEntity, bool>> passes, IReadOnlyDictionary<string, JsonElement> values) =>
        Expression.Lambda<Func<TEntity, bool>>(new Substitute(passes.Parameters[0], values).Visit(passes.Body), passes.Parameters);

    // the old state of an update: the new one with the changed properties as they were
    private static Dictionary<string, JsonElement> Merge(IReadOnlyDictionary<string, JsonElement>? after, IReadOnlyDictionary<string, JsonElement> before)
    {
        var merged = new Dictionary<string, JsonElement>(after ?? new Dictionary<string, JsonElement>());
        foreach (var (name, value) in before)
        {
            merged[name] = value;
        }

        return merged;
    }

    // a hard deleted row: every rule must read only its own properties (the snapshot); one through a related row does not hold, there is no row to join
    private static bool Holds<TEntity>(Expression<Func<TEntity, bool>> before)
    {
        if (new Uses(before.Parameters[0]).Find(before.Body))
        {
            return false;
        }

        try
        {
            return Expression.Lambda<Func<bool>>(before.Body).Compile(preferInterpretation: true)();
        }
        catch (Exception exception) when (exception is NullReferenceException or InvalidOperationException or InvalidCastException)
        {
            return false;
        }
    }

    // only the columns of the set: navigations are not loaded, hidden properties and protected ones the owner may not read never leave
    private static HashSet<string> Columns(IServiceProvider services, ODataEntityRegistration set, IReadOnlySet<string> denied) =>
    [
        .. services.DbContextFor(set.EntityType).Model.FindEntityType(set.EntityType)!.GetProperties()
            .Where(p => !p.IsShadowProperty() && !set.HiddenProperties.Contains(p.Name) && !denied.Contains(p.Name))
            .Select(p => JsonNamingPolicy.CamelCase.ConvertName(p.Name)),
    ];

    private static JsonObject Keep(JsonObject data, HashSet<string> columns)
    {
        foreach (var name in data.Select(p => p.Key).Where(name => !columns.Contains(name)).ToList())
        {
            data.Remove(name);
        }

        return data;
    }

    private sealed class Substitute(ParameterExpression row, IReadOnlyDictionary<string, JsonElement> values) : ExpressionVisitor
    {
        protected override Expression VisitMember(MemberExpression node) =>
            node.Expression == row && node.Member is PropertyInfo property && values.TryGetValue(property.Name, out var value)
                ? Expression.Constant(value.Deserialize(property.PropertyType, JsonSerializerOptions.Web), property.PropertyType)
                : base.VisitMember(node);
    }

    private sealed class Uses(ParameterExpression row) : ExpressionVisitor
    {
        private bool _found;

        public bool Find(Expression body)
        {
            Visit(body);
            return _found;
        }

        protected override Expression VisitParameter(ParameterExpression node)
        {
            _found |= node == row;
            return node;
        }
    }
}
