using System.Globalization;
using Coworkee.Contracts.Query;
using Microsoft.OData.Edm;

namespace Coworkee.OData.Query;

/// <summary>The query fields of an entity set, read from the EDM model: what <see cref="ODataQueryTranslator"/> needs to turn a saved query into a $filter on the server.</summary>
public static class EdmQueryFields
{
    /// <summary>
    /// The properties of the set and, one level deep, those of its single-valued navigations (<c>Customer.Name</c>). Properties only some users see
    /// are part of the model and so listed; hidden ones are not in the model.
    /// </summary>
    public static IReadOnlyList<QueryField> For(IEdmModel model, string entitySet)
    {
        var set = model.EntityContainer.FindEntitySet(entitySet) ?? throw new ArgumentException($"The model has no entity set '{entitySet}'.", nameof(entitySet));
        var type = set.EntityType;
        var fields = Properties(type, prefix: null).ToList();
        foreach (var navigation in type.NavigationProperties().Where(n => !n.Type.IsCollection()))
        {
            fields.AddRange(Properties(navigation.ToEntityType(), navigation.Name + "."));
        }

        return fields;
    }

    /// <summary>
    /// The field at <paramref name="path"/>: a property of the set or of a single-valued navigation at any depth, written with dots or slashes
    /// (<c>Customer.Country.Name</c>, <c>Customer/Country/Name</c>), as an OData <c>$filter</c> reads it. Named with dots, in the model's spelling.
    /// </summary>
    /// <returns><c>null</c> when the path leads to no property a query can compare (a collection on the way, an unknown name, a complex value).</returns>
    internal static QueryField? Resolve(IEdmModel model, string entitySet, string path)
    {
        if (model.EntityContainer.FindEntitySet(entitySet) is not { } set)
        {
            return null;
        }

        var segments = path.Split('.', '/');
        IEdmStructuredType type = set.EntityType;
        var names = new List<string>(segments.Length);
        foreach (var segment in segments[..^1])
        {
            if (FindProperty(type, segment) is not IEdmNavigationProperty navigation || navigation.Type.IsCollection())
            {
                return null;
            }

            names.Add(navigation.Name);
            type = navigation.ToEntityType();
        }

        return FindProperty(type, segments[^1]) is IEdmStructuralProperty property ? Field(string.Join('.', [.. names, property.Name]), property) : null;
    }

    /// <summary>The entity set whose key a Guid field holds: the key of the set (or of a navigation's target) itself, or the foreign key of a navigation.</summary>
    internal static IEdmEntitySet? Reference(IEdmModel model, string entitySet, string path)
    {
        if (model.EntityContainer.FindEntitySet(entitySet) is not { } set)
        {
            return null;
        }

        var segments = path.Split('.', '/');
        IEdmNavigationSource source = set;
        foreach (var segment in segments[..^1])
        {
            if (FindProperty(source.EntityType, segment) is not IEdmNavigationProperty navigation || navigation.Type.IsCollection())
            {
                return null;
            }

            source = source.FindNavigationTarget(navigation);
        }

        var name = segments[^1];
        var type = source.EntityType;
        if (type.Key().ToList() is [var key] && string.Equals(key.Name, name, StringComparison.OrdinalIgnoreCase))
        {
            return source as IEdmEntitySet;
        }

        var foreign = type.NavigationProperties().FirstOrDefault(n => !n.Type.IsCollection()
            && (n.DependentProperties()?.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) == true
                || string.Equals(n.Name + "Id", name, StringComparison.OrdinalIgnoreCase)));
        return foreign is null ? null : source.FindNavigationTarget(foreign) as IEdmEntitySet;
    }

    private static IEdmProperty? FindProperty(IEdmStructuredType type, string name) =>
        type.FindProperty(name) ?? type.Properties().FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));

    private static IEnumerable<QueryField> Properties(IEdmStructuredType type, string? prefix) =>
        type.Properties().OfType<IEdmStructuralProperty>().Select(p => Field(prefix + p.Name, p)).OfType<QueryField>();

    private static QueryField? Field(string name, IEdmStructuralProperty property)
    {
        var reference = property.Type;
        var nullable = reference.IsNullable;
        var definition = reference.Definition;
        if (definition is IEdmEnumType enumType)
        {
            return new QueryField(name, name, QueryFieldType.Enum)
            {
                Flags = enumType.IsFlags,
                Nullable = nullable,
                Options = [.. enumType.Members.Where(m => !enumType.IsFlags || m.Value.Value != 0).Select(m => new QueryOption(m.Name, m.Name))],
            };
        }

        var kind = reference.PrimitiveKind() switch
        {
            EdmPrimitiveTypeKind.String => QueryFieldType.Text,
            EdmPrimitiveTypeKind.Boolean => QueryFieldType.Boolean,
            EdmPrimitiveTypeKind.Guid => QueryFieldType.Guid,
            EdmPrimitiveTypeKind.Date => QueryFieldType.Date,
            EdmPrimitiveTypeKind.DateTimeOffset => QueryFieldType.DateTime,
            EdmPrimitiveTypeKind.Byte or EdmPrimitiveTypeKind.SByte or EdmPrimitiveTypeKind.Int16 or EdmPrimitiveTypeKind.Int32 or EdmPrimitiveTypeKind.Int64
                or EdmPrimitiveTypeKind.Single or EdmPrimitiveTypeKind.Double or EdmPrimitiveTypeKind.Decimal => QueryFieldType.Number,
            _ => (QueryFieldType?)null,
        };
        return kind is { } type ? new QueryField(name, name, type) { Nullable = nullable } : null;
    }
}
