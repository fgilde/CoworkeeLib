namespace Coworkee.OData;

public sealed class ODataEntityRegistry
{
    // replaced as a whole on every change: requests read it while a set is added or replaced at runtime
    private volatile ODataEntityRegistration[] _entities = [];
    private int _version;

    // the registrations of types a set had before it was replaced or removed: a request routed to such a type before the change keeps its rules
    private volatile ODataEntityRegistration[] _retired = [];
    private readonly List<Transfer.ODataImportRegistration> _imports = [];
    private readonly Dictionary<(Type, string), Contracts.Data.FacetBehaviorAttribute> _facets = [];
    private readonly Dictionary<Type, System.Linq.Expressions.LambdaExpression[]> _searchFields = [];
    private readonly Dictionary<Type, System.Linq.Expressions.LambdaExpression[]> _globalSearchFields = [];

    public IReadOnlyList<ODataEntityRegistration> Entities => _entities;

    /// <summary>Counts the changes of the sets after startup (<see cref="AddOrReplace"/>, <see cref="Remove"/>): what is built from the sets is built again when it differs.</summary>
    public int Version => Volatile.Read(ref _version);

    public IReadOnlyList<Transfer.ODataImportRegistration> Imports => _imports;

    public ODataEntityRegistration? Find(string entitySet) =>
        _entities.FirstOrDefault(e => string.Equals(e.EntitySet, entitySet, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The registration of the type. A type a set had before <see cref="AddOrReplace"/> or <see cref="Remove"/> keeps its last registration here (not in
    /// <see cref="Entities"/>): without it, a request in flight on that type would pass as a type without a permission and without protected properties.
    /// </summary>
    public ODataEntityRegistration? Find(Type entityType) =>
        Array.Find(_entities, e => e.EntityType == entityType) ?? Array.Find(_retired, e => e.EntityType == entityType);

    public Transfer.ODataImportRegistration? FindImport(string entitySet) =>
        _imports.FirstOrDefault(i => string.Equals(i.EntitySet, entitySet, StringComparison.OrdinalIgnoreCase));

    /// <summary>The behavior of the facet on a property: configured with ConfigureFacet, else its [FacetBehavior].</summary>
    public Contracts.Data.FacetBehaviorAttribute? FacetBehavior(Type entityType, System.Reflection.PropertyInfo property) =>
        _facets.TryGetValue((entityType, property.Name), out var behavior) ? behavior
            : System.Reflection.CustomAttributeExtensions.GetCustomAttribute<Contracts.Data.FacetBehaviorAttribute>(property);

    internal void Add(Transfer.ODataImportRegistration import)
    {
        _imports.Add(import);
        CheckImportKeys();
    }

    internal void Configure(Type entityType, string property, Contracts.Data.FacetBehaviorAttribute behavior) => _facets[(entityType, property)] = behavior;

    internal void SearchFields(Type entityType, System.Linq.Expressions.LambdaExpression[] fields) => _searchFields[entityType] = fields;

    internal void GlobalSearchFields(Type entityType, System.Linq.Expressions.LambdaExpression[] fields) => _globalSearchFields[entityType] = fields;

    /// <summary>
    /// The fields declared for searching the set: the entity's own (ISearchable), else those of AddODataEntity (<see cref="ODataEntityOptions{TEntity}.SearchFields"/>),
    /// else those of its global search (AddGlobalSearch); null when none are declared.
    /// </summary>
    internal System.Linq.Expressions.Expression<Func<TEntity, string?>>[]? DeclaredSearchFields<TEntity>()
        where TEntity : class =>
        typeof(Nextended.Core.Contracts.ISearchable<TEntity>).IsAssignableFrom(typeof(TEntity)) ? Nextended.Core.Contracts.ISearchable<TEntity>.GetSearchProperties()
        : (_searchFields.GetValueOrDefault(typeof(TEntity)) ?? _globalSearchFields.GetValueOrDefault(typeof(TEntity))) is { } fields
            ? [.. fields.Cast<System.Linq.Expressions.Expression<Func<TEntity, string?>>>()]
            : null;

    /// <summary>The fields <c>$search</c> looks in: the <see cref="DeclaredSearchFields{TEntity}"/>, else every string property.</summary>
    internal System.Linq.Expressions.Expression<Func<TEntity, string?>>[] SearchFields<TEntity>()
        where TEntity : class =>
        DeclaredSearchFields<TEntity>() ?? Nextended.Core.Contracts.ISearchable<TEntity>.GetSearchProperties();

    /// <summary>The fields the entity's registration declares (AddODataEntity), which a global search without own fields takes.</summary>
    internal System.Linq.Expressions.LambdaExpression[]? EntitySearchFields(Type entityType) => _searchFields.GetValueOrDefault(entityType);

    internal void Add(ODataEntityRegistration registration)
    {
        if (_entities.Any(e => e.EntityType == registration.EntityType || string.Equals(e.EntitySet, registration.EntitySet, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException($"{registration.EntityType.Name} or the entity set {registration.EntitySet} is registered twice.");
        }

        _entities = [.. _entities, registration];
        CheckImportKeys();
    }

    /// <summary>A set added while the app runs, or the set of that name with another entity type (<see cref="ODataRuntimeSets"/> rebuilds models and routes).</summary>
    internal void AddOrReplace(ODataEntityRegistration registration)
    {
        lock (_imports)
        {
            var others = _entities.Where(e => !string.Equals(e.EntitySet, registration.EntitySet, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (others.Any(e => e.EntityType == registration.EntityType))
            {
                throw new InvalidOperationException($"{registration.EntityType.Name} is the type of another entity set already.");
            }

            Retire([.. others, registration]);
            _entities = [.. others, registration];
            Interlocked.Increment(ref _version);
        }
    }

    internal bool Remove(string entitySet)
    {
        lock (_imports)
        {
            var others = _entities.Where(e => !string.Equals(e.EntitySet, entitySet, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (others.Length == _entities.Length)
            {
                return false;
            }

            Retire(others);
            _entities = others;
            Interlocked.Increment(ref _version);
            return true;
        }
    }

    // ponytail: one registration per replaced type stays for the life of the process, like the emitted type itself
    private void Retire(ODataEntityRegistration[] kept) =>
        _retired = [.. _retired.Where(r => kept.All(k => k.EntityType != r.EntityType)), .. _entities.Where(e => kept.All(k => k.EntityType != e.EntityType))];

    // an import that updates finds rows by a Guid; the set may be registered before or after its import
    private void CheckImportKeys()
    {
        foreach (var import in _imports.Where(i => i.Update is not null))
        {
            if (Find(import.EntitySet) is { } set && set.KeyType != typeof(Guid))
            {
                throw new InvalidOperationException(
                    $"The import of {set.EntitySet} updates rows by a Guid key, but {set.EntityType.Name} is keyed by {set.Key} ({set.KeyType.Name}). Register the import without an id, so it only creates rows.");
            }
        }
    }
}
