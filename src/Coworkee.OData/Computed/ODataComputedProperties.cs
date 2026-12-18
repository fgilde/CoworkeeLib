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
    public IReadOnlyList<ODataComputedProperty> All
    {
        get
        {
            if (_all is { } all && all.Version == registry.Version)
            {
                return all.Properties;
            }

            lock (_gate)
            {
                var version = registry.Version;
                if (_all is not { } current || current.Version != version)
                {
                    _all = current = new Collected(version, [.. sources.SelectMany(s => s.Properties(registry))]);
                }

                return current.Properties;
            }
        }
    }

    public IEnumerable<ODataComputedProperty> Of(Type entityType) => All.Where(p => p.EntityType == entityType);

    // the properties of every route's model
    internal ODataComputedProperty? Find(IEdmProperty property) => _edm.TryGetValue(property, out var computed) ? computed : null;

    /// <param name="name">The property's name on the route (lower camel case on some).</param>
    internal void AddTo(EdmModel model, Func<string, string> name)
    {
        foreach (var property in All)
        {
            if (model.FindDeclaredType(property.EntityType.FullName) is EdmEntityType type)
            {
                var kind = EdmCoreModel.Instance.GetPrimitiveType(Kind(property.Type));
                _edm.AddOrUpdate(type.AddStructuralProperty(name(property.Name), new EdmPrimitiveTypeReference(kind, true)), property);
            }
        }
    }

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

    private sealed record Collected(long Version, IReadOnlyList<ODataComputedProperty> Properties);
}
