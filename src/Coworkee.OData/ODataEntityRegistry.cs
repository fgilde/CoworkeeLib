using System.Linq.Expressions;
using Coworkee.Contracts.Data;
using Coworkee.OData.Transfer;
using Microsoft.Extensions.Primitives;

namespace Coworkee.OData;

/// <summary>
/// The entity sets of the app, their imports, facet behaviors and search fields. Sets are registered at startup (<c>AddODataEntity</c>) and may be
/// added, replaced and removed while the app runs (<see cref="ODataRuntime.ApplyAsync"/>). Every read is a snapshot: a change replaces the whole
/// state, so requests read while another thread changes it.
/// </summary>
public sealed class ODataEntityRegistry
{
    private readonly Lock _gate = new();
    private readonly System.Collections.Concurrent.ConcurrentDictionary<(string Set, string Property), byte> _sharedHiddenSeen;

    // never changed in place: every change builds the next state and swaps the reference
    private volatile State _state;
    private volatile CancellationTokenSource _changed = new();

    // the app's registry once its first models are built: sets then change through ODataRuntime.ApplyAsync only. Written under the gate.
    private volatile bool _served;

    public ODataEntityRegistry()
        : this(new(0, [], [], [], [], [], [], []), new())
    {
    }

    private ODataEntityRegistry(State state, System.Collections.Concurrent.ConcurrentDictionary<(string Set, string Property), byte> sharedHiddenSeen) =>
        (_state, _sharedHiddenSeen) = (state, sharedHiddenSeen);

    /// <summary>The sets, as they are now: the list never changes, a change of the sets gives a new list.</summary>
    public IReadOnlyList<ODataEntityRegistration> Entities => _state.EntityList;

    /// <summary>
    /// Counts the changes of the sets after startup (<see cref="AddOrReplace"/>, <see cref="Remove"/>). What is built from the sets and kept reads the
    /// version first, then the sets, and builds again when the version differs.
    /// </summary>
    public long Version => _state.Version;

    /// <summary>The imports, as they are now (a snapshot like <see cref="Entities"/>).</summary>
    public IReadOnlyList<ODataImportRegistration> Imports => _state.ImportList;

    /// <summary>
    /// Fires once when sets changed at runtime and the models and routes of the new sets are in place (the end of <see cref="ODataRuntime.ApplyAsync"/>);
    /// ask for a new token after that. A cached list does not need it: it compares <see cref="Version"/>.
    /// </summary>
    public IChangeToken ChangeToken() => new CancellationChangeToken(_changed.Token);

    public ODataEntityRegistration? Find(string entitySet) => Array.Find(_state.Entities, e => IsSet(e.EntitySet, entitySet));

    /// <summary>The registration of the set that has this type now; null for a type no set has (any more). <see cref="Find(Type)"/> also answers for the types sets had before.</summary>
    public ODataEntityRegistration? FindSet(Type entityType) => Array.Find(_state.Entities, e => e.EntityType == entityType);

    /// <summary>
    /// The registration of the type. A type a set had before <see cref="AddOrReplace"/> or <see cref="Remove"/> keeps its last registration here (not in
    /// <see cref="Entities"/>): without it, a request in flight on that type would pass as a type without a permission and without protected properties.
    /// </summary>
    public ODataEntityRegistration? Find(Type entityType)
    {
        var state = _state;
        return Array.Find(state.Entities, e => e.EntityType == entityType) ?? Array.Find(state.Retired, e => e.EntityType == entityType);
    }

    /// <summary>The last registrations of the types sets had before they were replaced or removed, oldest first.</summary>
    internal IReadOnlyList<ODataEntityRegistration> Retired => _state.Retired;

    public ODataImportRegistration? FindImport(string entitySet) => Array.Find(_state.Imports, i => IsSet(i.EntitySet, entitySet));

    /// <summary>The behavior of the facet on a property: configured with ConfigureFacet (or <see cref="ODataRuntimeSet.Facet"/>), else its [FacetBehavior].</summary>
    public FacetBehaviorAttribute? FacetBehavior(Type entityType, System.Reflection.PropertyInfo property) =>
        _state.Facets.TryGetValue((entityType, property.Name), out var behavior) ? behavior
            : System.Reflection.CustomAttributeExtensions.GetCustomAttribute<FacetBehaviorAttribute>(property);

    /// <summary>
    /// Adds a set while the app runs, or replaces the set of that name (another entity type, permission, hidden properties), with what
    /// <paramref name="configure"/> gives it: facet behaviors, search fields, an import. A set added at runtime is replaced as a whole: its import and
    /// the facets and search fields of <paramref name="registration"/>'s type are gone unless given again. A set of the app's code (<c>AddODataEntity</c>)
    /// keeps its type, and with it what the startup configured (<c>ConfigureFacet</c>, <c>SearchFields</c>, <c>AddODataImport</c>);
    /// <paramref name="configure"/> adds to that or replaces single entries.
    /// Once the app serves its sets (the first OData model is built), call it inside <see cref="ODataRuntime.ApplyAsync"/>, on the registry that call
    /// hands out: that builds the models first and then shows sets, models and routes together. The app's registry itself refuses the call then.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The type is the type of another set, has no key property, the set is one of the app's code and would get another type, an import that
    /// updates rows meets a key that is not a Guid, or it is the app's registry and the app serves its sets already; nothing changed.
    /// </exception>
    public void AddOrReplace(ODataEntityRegistration registration, Action<ODataRuntimeSet>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(registration);
        var set = new ODataRuntimeSet(registration);
        configure?.Invoke(set);
        _ = registration.KeyType; // throws without the key property: found here, not when every route builds its model
        lock (_gate)
        {
            RefuseWhenServed();
            var state = _state;
            ODataEntityRegistration[] entities = [.. state.Entities.Where(e => !IsSet(e.EntitySet, registration.EntitySet)), registration];
            if (entities.Count(e => e.EntityType == registration.EntityType) > 1)
            {
                throw new InvalidOperationException($"{registration.EntityType.Name} is the type of another entity set already.");
            }

            // a set of the app's code: its facets, search fields and import were configured at startup for its type, and are kept with it
            var compiled = Array.Exists(state.Startup, s => IsSet(s, registration.EntitySet));
            if (compiled && Array.Find(state.Entities, e => IsSet(e.EntitySet, registration.EntitySet))!.EntityType != registration.EntityType)
            {
                throw new InvalidOperationException(
                    $"{registration.EntitySet} is a set of the app's code (AddODataEntity): it keeps its type at runtime. Remove it first to give the name to {registration.EntityType.Name}.");
            }

            var facets = state.Facets.Where(f => compiled || f.Key.Type != registration.EntityType).ToDictionary();
            foreach (var (property, behavior) in set.Facets)
            {
                facets[(registration.EntityType, property)] = behavior;
            }

            var search = state.SearchFields.Where(f => compiled || f.Key != registration.EntityType).ToDictionary();
            if (set.SearchFields is { } fields)
            {
                search[registration.EntityType] = fields;
            }

            ODataImportRegistration[] imports =
                [.. state.Imports.Where(i => (compiled && set.Imports.Count == 0) || !IsSet(i.EntitySet, registration.EntitySet)), .. set.Imports];
            Change(new State(state.Version + 1, entities, Retire(state, entities), imports, facets, search, state.GlobalSearchFields, state.Startup));
        }
    }

    /// <summary>
    /// Removes a set and its import while the app runs; false when there is no set of that name. Once the app serves its sets, call it inside
    /// <see cref="ODataRuntime.ApplyAsync"/>, like <see cref="AddOrReplace"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">It is the app's registry and the app serves its sets already.</exception>
    public bool Remove(string entitySet)
    {
        lock (_gate)
        {
            RefuseWhenServed();
            var state = _state;
            var entities = state.Entities.Where(e => !IsSet(e.EntitySet, entitySet)).ToArray();
            if (entities.Length == state.Entities.Length)
            {
                return false;
            }

            Change(new State(state.Version + 1, entities, Retire(state, entities), [.. state.Imports.Where(i => !IsSet(i.EntitySet, entitySet))],
                state.Facets, state.SearchFields, state.GlobalSearchFields, [.. state.Startup.Where(s => !IsSet(s, entitySet))]));
            return true;
        }
    }

    internal void Add(ODataImportRegistration import)
    {
        lock (_gate)
        {
            Change(_state.With(imports: [.. _state.Imports, import]));
        }
    }

    internal void Configure(Type entityType, string property, FacetBehaviorAttribute behavior)
    {
        lock (_gate)
        {
            Change(_state.With(facets: new(_state.Facets) { [(entityType, property)] = behavior }));
        }
    }

    internal void SearchFields(Type entityType, LambdaExpression[] fields)
    {
        lock (_gate)
        {
            Change(_state.With(searchFields: new(_state.SearchFields) { [entityType] = fields }));
        }
    }

    internal void GlobalSearchFields(Type entityType, LambdaExpression[] fields)
    {
        lock (_gate)
        {
            Change(_state.With(globalSearchFields: new(_state.GlobalSearchFields) { [entityType] = fields }));
        }
    }

    /// <summary>
    /// The fields declared for searching the set: the entity's own (ISearchable), else those of AddODataEntity (<see cref="ODataEntityOptions{TEntity}.SearchFields"/>),
    /// else those of its global search (AddGlobalSearch); null when none are declared.
    /// </summary>
    internal Expression<Func<TEntity, string?>>[]? DeclaredSearchFields<TEntity>()
        where TEntity : class
    {
        var state = _state;
        return typeof(Nextended.Core.Contracts.ISearchable<TEntity>).IsAssignableFrom(typeof(TEntity)) ? Nextended.Core.Contracts.ISearchable<TEntity>.GetSearchProperties()
            : (state.SearchFields.GetValueOrDefault(typeof(TEntity)) ?? state.GlobalSearchFields.GetValueOrDefault(typeof(TEntity))) is { } fields
                ? [.. fields.Cast<Expression<Func<TEntity, string?>>>()]
                : null;
    }

    /// <summary>The fields <c>$search</c> looks in: the <see cref="DeclaredSearchFields{TEntity}"/>, else every string property.</summary>
    internal Expression<Func<TEntity, string?>>[] SearchFields<TEntity>()
        where TEntity : class =>
        DeclaredSearchFields<TEntity>() ?? Nextended.Core.Contracts.ISearchable<TEntity>.GetSearchProperties();

    /// <summary>The fields the entity's registration declares (AddODataEntity), which a global search without own fields takes.</summary>
    internal LambdaExpression[]? EntitySearchFields(Type entityType) => _state.SearchFields.GetValueOrDefault(entityType);

    internal void Add(ODataEntityRegistration registration)
    {
        lock (_gate)
        {
            if (_state.Entities.Any(e => e.EntityType == registration.EntityType || IsSet(e.EntitySet, registration.EntitySet)))
            {
                throw new InvalidOperationException($"{registration.EntityType.Name} or the entity set {registration.EntitySet} is registered twice.");
            }

            // startup: the version stays, nothing was built from the sets yet
            Change(_state.With(entities: [.. _state.Entities, registration], startup: [.. _state.Startup, registration.EntitySet]));
        }
    }

    /// <summary>
    /// A copy of its own with the sets as they are now: what is built from the sets reads one state from it, and a change at runtime is made on
    /// one and shown with <see cref="Adopt"/> once the models built.
    /// </summary>
    internal ODataEntityRegistry Detach() => new(_state, _sharedHiddenSeen);

    /// <summary>
    /// From here on <see cref="AddOrReplace"/> and <see cref="Remove"/> on this registry throw (a <see cref="Detach"/>ed copy takes them): models
    /// are built from its sets, and a change that does not go through <see cref="ODataRuntime.ApplyAsync"/> would leave sets without models, or with
    /// models that do not build. A call that is changing the sets right now ends first.
    /// </summary>
    internal void Serve()
    {
        lock (_gate)
        {
            _served = true;
        }
    }

    /// <summary>
    /// The sets of <paramref name="changed"/>, a <see cref="Detach"/>ed copy of this registry, become this registry's, in one step. Nothing else
    /// changed the sets since the copy was taken: the registry is served (<see cref="Serve"/>) and <see cref="ODataRuntime.ApplyAsync"/> runs one call at a time.
    /// </summary>
    internal void Adopt(ODataEntityRegistry changed)
    {
        lock (_gate)
        {
            _state = changed._state;
        }
    }

    /// <summary>The models and routes of the changed sets are in place: <see cref="ChangeToken"/> fires (MVC builds its controllers and endpoints again inside this call).</summary>
    internal void Signal()
    {
        // not disposed: ChangeToken() may have read the source just before the swap, and a source without timer or wait handle holds nothing
        var changed = _changed;
        _changed = new CancellationTokenSource();
        changed.Cancel();
    }

    /// <summary>True the first time a hidden property a shared base keeps is found for a set: its warning is logged once, not at every build of the model.</summary>
    internal bool FirstSharedHidden(string entitySet, string property) => _sharedHiddenSeen.TryAdd((entitySet, property), 0);

    private void RefuseWhenServed()
    {
        if (_served)
        {
            throw new InvalidOperationException(
                "The app serves its entity sets already: call AddOrReplace and Remove inside ODataRuntime.ApplyAsync, on the registry that call hands out. It builds the models before it shows the sets.");
        }
    }

    private static bool IsSet(string entitySet, string other) => string.Equals(entitySet, other, StringComparison.OrdinalIgnoreCase);

    // ponytail: one registration per replaced type stays for the life of the process (and its facets and search fields), like the emitted type itself
    private static ODataEntityRegistration[] Retire(State state, ODataEntityRegistration[] kept) =>
        [.. state.Retired.Concat(state.Entities).Where(r => Array.TrueForAll(kept, k => k.EntityType != r.EntityType)).DistinctBy(r => r.EntityType)];

    // an import that updates finds rows by a Guid; the set may be registered before or after its import. Refused before the state is swapped.
    private void Change(State next)
    {
        foreach (var import in next.Imports.Where(i => i.Update is not null))
        {
            if (Array.Find(next.Entities, e => IsSet(e.EntitySet, import.EntitySet)) is { } set && set.KeyType != typeof(Guid))
            {
                throw new InvalidOperationException(
                    $"The import of {set.EntitySet} updates rows by a Guid key, but {set.EntityType.Name} is keyed by {set.Key} ({set.KeyType.Name}). Register the import without an id, so it only creates rows.");
            }
        }

        _state = next;
    }

    private sealed class State(
        long version, ODataEntityRegistration[] entities, ODataEntityRegistration[] retired, ODataImportRegistration[] imports,
        Dictionary<(Type Type, string Property), FacetBehaviorAttribute> facets, Dictionary<Type, LambdaExpression[]> searchFields, Dictionary<Type, LambdaExpression[]> globalSearchFields,
        string[] startup)
    {
        /// <summary>The names of the sets the app's code registered (AddODataEntity) and that were not removed since.</summary>
        public string[] Startup { get; } = startup;

        public long Version { get; } = version;

        public ODataEntityRegistration[] Entities { get; } = entities;

        /// <summary>The registrations of types a set had before it was replaced or removed.</summary>
        public ODataEntityRegistration[] Retired { get; } = retired;

        public ODataImportRegistration[] Imports { get; } = imports;

        public Dictionary<(Type Type, string Property), FacetBehaviorAttribute> Facets { get; } = facets;

        public Dictionary<Type, LambdaExpression[]> SearchFields { get; } = searchFields;

        public Dictionary<Type, LambdaExpression[]> GlobalSearchFields { get; } = globalSearchFields;

        // what callers get: they cannot write to the arrays
        public IReadOnlyList<ODataEntityRegistration> EntityList { get; } = Array.AsReadOnly(entities);

        public IReadOnlyList<ODataImportRegistration> ImportList { get; } = Array.AsReadOnly(imports);

        public State With(
            ODataEntityRegistration[]? entities = null, ODataImportRegistration[]? imports = null,
            Dictionary<(Type Type, string Property), FacetBehaviorAttribute>? facets = null, Dictionary<Type, LambdaExpression[]>? searchFields = null,
            Dictionary<Type, LambdaExpression[]>? globalSearchFields = null, string[]? startup = null) =>
            new(Version, entities ?? Entities, Retired, imports ?? Imports, facets ?? Facets, searchFields ?? SearchFields, globalSearchFields ?? GlobalSearchFields, startup ?? Startup);
    }
}
