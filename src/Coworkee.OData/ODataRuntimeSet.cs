using System.Linq.Expressions;
using Coworkee.Contracts.Data;
using Coworkee.OData.Transfer;

namespace Coworkee.OData;

/// <summary>
/// What a set added at runtime gets beyond its registration (<see cref="ODataEntityRegistry.AddOrReplace"/>), by property name: the entity type is
/// not known at compile time. The counterpart of <c>ConfigureFacet</c>, <c>SearchFields</c> and <c>AddODataImport</c> at startup.
/// </summary>
public sealed class ODataRuntimeSet
{
    private readonly ODataEntityRegistration _registration;

    internal ODataRuntimeSet(ODataEntityRegistration registration) => _registration = registration;

    internal Dictionary<string, FacetBehaviorAttribute> Facets { get; } = [];

    internal LambdaExpression[]? SearchFields { get; private set; }

    internal List<ODataImportRegistration> Imports { get; } = [];

    /// <summary>How the facet on a property looks and combines its values, like [FacetBehavior] on the property.</summary>
    public ODataRuntimeSet Facet(string property, Action<FacetBehaviorAttribute> configure)
    {
        var behavior = new FacetBehaviorAttribute();
        configure(behavior);
        Facets[Property(property).Name] = behavior;
        return this;
    }

    /// <summary>The string properties <c>$search</c> looks in; without this call every string property (unless the type is ISearchable).</summary>
    public ODataRuntimeSet Search(params string[] properties)
    {
        var row = Expression.Parameter(_registration.EntityType, "e");
        SearchFields =
        [
            .. properties.Select(Property).Select(p => p.PropertyType == typeof(string)
                ? Expression.Lambda(typeof(Func<,>).MakeGenericType(_registration.EntityType, typeof(string)), Expression.Property(row, p), row)
                : throw new ArgumentException($"{_registration.EntityType.Name}.{p.Name} is not a string: $search reads string properties.", nameof(properties))),
        ];
        return this;
    }

    /// <summary>How rows of an uploaded sheet become commands of the set; replaces the import the set had.</summary>
    public ODataRuntimeSet Import(ODataImportRegistration import)
    {
        if (!string.Equals(import.EntitySet, _registration.EntitySet, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"The import is one of {import.EntitySet}, not of {_registration.EntitySet}.", nameof(import));
        }

        Imports.Clear();
        Imports.Add(import);
        return this;
    }

    private System.Reflection.PropertyInfo Property(string name) =>
        _registration.EntityType.GetProperty(name) ?? throw new ArgumentException($"{_registration.EntityType.Name} has no property {name}.", nameof(name));
}
