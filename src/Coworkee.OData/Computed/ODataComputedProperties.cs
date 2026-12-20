using Microsoft.OData.Edm;

namespace Coworkee.OData.Computed;

/// <summary>The computed properties of all sources, added to the EDM model as nullable structural properties.</summary>
public sealed class ODataComputedProperties(ODataEntityRegistry registry, IEnumerable<IODataComputedPropertySource> sources)
{
    private readonly Lock _gate = new();
    private volatile Collected? _all;
    // weak keys: the models are built again when a set changes at runtime, and the properties of a model go with it
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<IEdmProperty, ODataComputedProperty> _edm = new();

    /// <summary>Collected once per <see cref="ODataEntityRegistry.Version"/>: a set added at runtime may bring computed properties.</summary>
    public IReadOnlyList<ODataComputedProperty> All => Current().Properties;

    /// <summary>
    /// The computed properties of the type. A type a set had before it was replaced or removed at runtime keeps the ones it had: a request in
    /// flight on it, or a navigation that still reaches it, is checked for their permissions.
    /// </summary>
    public IEnumerable<ODataComputedProperty> Of(Type entityType)
    {
        var current = Current();
        return current.Properties.Concat(current.Retired).Where(p => p.EntityType == entityType);
    }

    // the properties of every route's model
    internal ODataComputedProperty? Find(IEdmProperty property) => _edm.TryGetValue(property, out var computed) ? computed : null;

    /// <summary>What the sources give for <paramref name="sets"/>, a detached copy of the registry; nothing is kept.</summary>
    internal IReadOnlyList<ODataComputedProperty> Collect(ODataEntityRegistry sets) => [.. sources.SelectMany(s => s.Properties(sets))];

    /// <summary>The properties of the version of <paramref name="sets"/> (a detached copy of the registry), collected once per version.</summary>
    internal IReadOnlyList<ODataComputedProperty> For(ODataEntityRegistry sets)
    {
        lock (_gate)
        {
            if (_all is not { } all || all.Version != sets.Version)
            {
                _all = all = Next(sets.Version, Collect(sets));
            }

            return all.Properties;
        }
    }

    /// <summary>The sets change (<paramref name="adopt"/>) and <paramref name="properties"/>, collected for them, are their computed properties, in one step for readers.</summary>
    internal void Publish(IReadOnlyList<ODataComputedProperty> properties, Action adopt)
    {
        lock (_gate)
        {
            adopt();
            _all = Next(registry.Version, properties);
        }
    }

    /// <param name="name">The property's name on the route (lower camel case on some).</param>
    internal void AddTo(EdmModel model, IReadOnlyList<ODataComputedProperty> properties, Func<string, string> name)
    {
        foreach (var property in properties)
        {
            if (model.FindDeclaredType(property.EntityType.FullName) is EdmEntityType type)
            {
                var kind = EdmCoreModel.Instance.GetPrimitiveType(Kind(property.Type));
                _edm.AddOrUpdate(type.AddStructuralProperty(name(property.Name), new EdmPrimitiveTypeReference(kind, true)), property);
            }
        }
    }

    private Collected Current()
    {
        if (_all is { } all && all.Version == registry.Version)
        {
            return all;
        }

        lock (_gate)
        {
            var sets = registry.Detach();
            if (_all is not { } current || current.Version != sets.Version)
            {
                _all = current = Next(sets.Version, Collect(sets));
            }

            return current;
        }
    }

    // ponytail: the properties of a type no source answers for any more stay for the life of the process, like the registration of that type
    private Collected Next(long version, IReadOnlyList<ODataComputedProperty> properties) =>
        new(version, properties,
        [
            .. (_all?.Retired ?? []).Concat(_all?.Properties ?? []).Where(old => properties.All(p => p.EntityType != old.EntityType)).DistinctBy(p => (p.EntityType, p.Name)),
        ]);

    private static EdmPrimitiveTypeKind Kind(Type type) => (Nullable.GetUnderlyingType(type) ?? type) switch
    {
        var t when t == typeof(bool) => EdmPrimitiveTypeKind.Boolean,
        var t when t == typeof(int) => EdmPrimitiveTypeKind.Int32,
        var t when t == typeof(long) => EdmPrimitiveTypeKind.Int64,
        var t when t == typeof(decimal) => EdmPrimitiveTypeKind.Decimal,
        var t when t == typeof(double) => EdmPrimitiveTypeKind.Double,
        var t when t == typeof(Guid) => EdmPrimitiveTypeKind.Guid,
        var t when t == typeof(DateTimeOffset) => EdmPrimitiveTypeKind.DateTimeOffset,
        _ => EdmPrimitiveTypeKind.String,
    };

    private sealed record Collected(long Version, IReadOnlyList<ODataComputedProperty> Properties, IReadOnlyList<ODataComputedProperty> Retired);
}
