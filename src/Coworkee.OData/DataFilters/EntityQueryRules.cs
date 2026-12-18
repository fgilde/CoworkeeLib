using System.Reflection;
using System.Linq.Expressions;
using Coworkee.Contracts.DataFilters;
using Coworkee.Contracts.Query;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OData.Edm;

namespace Coworkee.OData.DataFilters;

/// <summary>
/// Rules of the query builder (a <see cref="QueryGroup"/> as JSON) on an entity set, read exactly as data filters read them: the same fields, operators,
/// reference pickers and server-side translation, for other filters a module keeps (a webhook's filter).
/// </summary>
public static class EntityQueryRules
{
    private static readonly string[] TextNames = ["Name", "DisplayName", "Title", "FullName", "Code", "Number", "Email", "UserName"];

    /// <returns>What is wrong with the rules, or <c>null</c> when they parse against the set.</returns>
    public static string? Problem(IServiceProvider services, ODataEntityRegistration entity, string queryJson) => DataFilterQueries.Problem(services, entity, queryJson);

    /// <summary>The rules with every field in the model's spelling, as the editor offers it (store them this way).</summary>
    public static string Normalize(IServiceProvider services, ODataEntityRegistration entity, string queryJson) => DataFilterQueries.Normalize(services, entity, queryJson);

    /// <summary>The fields the rules name (<c>Name</c>, <c>Brand.Name</c>).</summary>
    public static IReadOnlyList<string> FieldsOf(string queryJson) =>
        QueryJson.Deserialize(queryJson) is { } query ? [.. query.Rules().Select(r => r.Field).OfType<string>().Where(f => f.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)] : [];

    /// <summary>
    /// The rows the rules let through as an expression EF translates (plain comparisons, values as constants), as of <paramref name="now"/> for relative dates;
    /// <c>null</c> when no rule is complete (every row passes).
    /// </summary>
    /// <exception cref="InvalidOperationException">The rules do not read against the model of the set.</exception>
    public static Expression<Func<TEntity, bool>>? Predicate<TEntity>(IServiceProvider services, ODataEntityRegistration entity, string queryJson, DateTimeOffset now)
    {
        var (option, problem) = DataFilterQueries.Parse(services, entity, queryJson, now);
        if (problem is not null)
        {
            throw new InvalidOperationException(problem);
        }

        if (option is null)
        {
            return null;
        }

        var where = (MethodCallExpression)option.ApplyTo(Enumerable.Empty<TEntity>().AsQueryable(), DataFilterQueries.ApplySettings()).Expression;
        return (Expression<Func<TEntity, bool>>)((UnaryExpression)where.Arguments[1]).Operand;
    }

    /// <summary>
    /// The first field the current user may not read, or null: a property of the set protected from him, or one of a related row (<c>Brand.Name</c>)
    /// whose set he may not read or whose property is protected from him. A filter on it would tell him what he cannot see.
    /// </summary>
    public static async Task<string?> UnreadableAsync(IServiceProvider services, ODataEntityRegistration set, IEnumerable<string> fields, CancellationToken cancellationToken)
    {
        var registry = services.GetRequiredService<ODataEntityRegistry>();
        foreach (var field in fields)
        {
            var segments = field.Split('.', '/');
            var type = set.EntityType;
            foreach (var navigation in segments[..^1])
            {
                type = ElementOf(type.GetProperty(navigation, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase)?.PropertyType) ?? type;
                if (registry.Find(type) is { } target && !await ODataEntityAccess.IsGrantedAsync(services, target.EntityType, cancellationToken))
                {
                    return field;
                }
            }

            if ((await ODataEntityAccess.DeniedPropertiesAsync(services, type, cancellationToken)).Contains(segments[^1]))
            {
                return field;
            }
        }

        return null;
    }

    // a collection navigation (Lines, ICollection<Line>) leads to the rows of its element type, whose set decides
    private static Type? ElementOf(Type? type) =>
        type is null || type == typeof(string) ? type
        : type.IsArray ? type.GetElementType()
        : type.IsGenericType && type.GetInterfaces().Append(type).FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>)) is { } enumerable
            ? enumerable.GetGenericArguments()[0]
            : type;

    /// <summary>
    /// The properties rules on the set may name, with those only some users see flagged and the set a key field picks from; asked deeper paths
    /// (<c>Parent.Widget.Quantity</c>) resolved and added. The data filter links of the set count as references too.
    /// </summary>
    public static async Task<IReadOnlyList<DataFilterFieldDto>> FieldsAsync(IServiceProvider services, ODataEntityRegistration entity, IReadOnlyList<string>? paths, CancellationToken cancellationToken)
    {
        var model = services.GetRequiredService<IEdmModel>();
        var registry = services.GetRequiredService<ODataEntityRegistry>();
        // a set the model lacks (the sets changed between the caller's read and this one, ODataRuntime.ApplyAsync) has no field a rule may name
        if (model.EntityContainer.FindEntitySet(entity.EntitySet)?.EntityType is not { } type)
        {
            return [];
        }

        var db = services.GetRequiredService<CoworkeeDbContext>();
        // an app without the data filter tables has no links
        var links = db.Model.FindEntityType(typeof(DataFilterLink)) is null
            ? []
            : await db.Set<DataFilterLink>().AsNoTracking().Where(l => l.EntitySet == entity.EntitySet).ToListAsync(cancellationToken);
        var fields = Query.EdmQueryFields.For(model, entity.EntitySet).ToList();
        foreach (var path in paths ?? [])
        {
            if (Query.EdmQueryFields.Resolve(model, entity.EntitySet, path) is { } field
                && !fields.Any(f => string.Equals(f.Name, field.Name, StringComparison.OrdinalIgnoreCase)))
            {
                fields.Add(field);
            }
        }

        return fields
            .Select(f => new DataFilterFieldDto(f.Name, f.Type, f.Nullable, f.Flags, f.Options, IsProtected(registry, entity, type, f.Name),
                f.Type == QueryFieldType.Guid ? Reference(registry, model, entity.EntitySet, f.Name, links) : null))
            .ToList();
    }

    // the rows a key field points to, picked by their text: the target of a navigation (or its key), else a data filter link
    private static DataFilterReferenceDto? Reference(ODataEntityRegistry registry, IEdmModel model, string entitySet, string path, List<DataFilterLink> links)
    {
        var name = Query.EdmQueryFields.Reference(model, entitySet, path)?.Name
            ?? links.FirstOrDefault(l => string.Equals(l.Property, path, StringComparison.OrdinalIgnoreCase))?.TargetSet;
        if (name is null || registry.Find(name) is not { } target || model.EntityContainer.FindEntitySet(target.EntitySet) is not { } set)
        {
            return null;
        }

        // ponytail: the first readable text property by a common name, else the first one; a set that wants another text names no API for it yet
        var texts = set.EntityType.StructuralProperties()
            .Where(p => p.Type.IsString() && !target.ProtectedProperties.ContainsKey(p.Name) && !target.SharedHidden.Contains(p.Name))
            .Select(p => p.Name)
            .ToList();
        var text = TextNames.Select(n => texts.FirstOrDefault(t => string.Equals(t, n, StringComparison.OrdinalIgnoreCase))).FirstOrDefault(t => t is not null)
            ?? texts.FirstOrDefault();
        return new DataFilterReferenceDto(target.EntitySet, target.Key, text is null ? [] : [text]);
    }

    // a property of a navigation (at any depth) counts by the registration of the set that shows the type it belongs to
    private static bool IsProtected(ODataEntityRegistry registry, ODataEntityRegistration entity, IEdmEntityType type, string name)
    {
        var dot = name.LastIndexOf('.');
        if (dot < 0)
        {
            return entity.ProtectedProperties.ContainsKey(name) || entity.SharedHidden.Contains(name);
        }

        IEdmEntityType? owner = type;
        foreach (var navigation in name[..dot].Split('.'))
        {
            owner = (owner?.FindProperty(navigation) as IEdmNavigationProperty)?.ToEntityType();
        }

        // also the type of a set that was removed, which the navigation of another set still reaches
        var other = registry.Entities.Concat(registry.Retired.Reverse()).FirstOrDefault(e => e.EntityType.Name == owner?.Name);
        var property = name[(dot + 1)..];
        return other is not null && (other.ProtectedProperties.ContainsKey(property) || other.SharedHidden.Contains(property));
    }
}
