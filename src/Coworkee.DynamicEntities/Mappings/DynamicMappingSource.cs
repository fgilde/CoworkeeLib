using Coworkee.Application.Authorization;
using Coworkee.Contracts.Data;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Records;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.Formulas;
using Coworkee.OData;
using Coworkee.OData.Mapping;

namespace Coworkee.DynamicEntities.Mappings;

/// <summary>
/// The records of dynamic sets as the source of a mapping: they read as their own formulas do (list labels and attributes, references, the owner,
/// children, constants), as the current user: a property with a read permission he lacks, and a reference, owner or children of a set he may not
/// read, is no value.
/// </summary>
internal sealed class DynamicMappingSource(IServiceProvider services, DynamicRuntime runtime, ODataEntityRegistry registry, IPermissionChecker permissions, RecordFormulas formulas)
    : IMappingSourceContext
{
    public bool Handles(Type entityType) => runtime.Current.Find(entityType) is not null;

    public async Task<IReadOnlyCollection<string>> ReadableAsync(Type entityType, CancellationToken cancellationToken)
    {
        var set = runtime.Current.Find(entityType)!;
        var readable = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var property in set.Definition(set.Schema.CurrentVersion).Properties.Where(p => p.Type != DynamicPropertyType.Files))
        {
            if (await ReadsAsync(property, cancellationToken))
            {
                readable.Add(property.Name);
            }
        }

        return readable;
    }

    public async Task<IReadOnlyList<FormulaFieldDto>?> FieldsAsync(Type entityType, CancellationToken cancellationToken)
    {
        var current = runtime.Current;
        var set = current.Find(entityType)!;
        var schemas = current.Sets.Select(s => new DynamicFormulaSchema(s.Schema.Key, s.Schema.EntitySet, s.Definition(s.Schema.CurrentVersion))).ToList();
        // what the user may not read: a property with a read permission he lacks, a schema he may not read (its references, owner and children)
        var denied = new HashSet<DynamicPropertyDefinition>(ReferenceEqualityComparer.Instance);
        var hidden = new HashSet<string>(StringComparer.Ordinal);
        foreach (var schema in schemas)
        {
            if (!await GrantedAsync(schema.Key, cancellationToken))
            {
                hidden.Add(schema.Key);
            }

            foreach (var property in schema.Definition.Properties)
            {
                if (!await ReadsAsync(property, cancellationToken))
                {
                    denied.Add(property);
                }
            }
        }

        return DynamicFormulaFields.Of(schemas.Single(s => s.Key == set.Schema.Key), schemas.Where(s => !hidden.Contains(s.Key)),
            property => !denied.Contains(property) && (property.Reference is not { } reference || !hidden.Contains(reference.Target)));
    }

    public async Task<IReadOnlyList<IFormulaContext>> ContextsAsync(IReadOnlyList<object> records, IReadOnlyList<Formula> parsed, CancellationToken cancellationToken)
    {
        if (records.Count == 0)
        {
            return [];
        }

        var set = runtime.Current.Find(records[0].GetType())!;
        var denied = new HashSet<FormulaPath>();
        foreach (var path in parsed.SelectMany(f => f.Paths).Distinct())
        {
            if (!await AllowedAsync(set, path, cancellationToken))
            {
                denied.Add(path);
            }
        }

        var hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, _) in parsed.SelectMany(f => f.Children).Distinct())
        {
            if (!await GrantedAsync(name, cancellationToken))
            {
                hidden.Add(name);
            }
        }

        var contexts = new List<IFormulaContext>(records.Count);
        foreach (var record in records.Cast<DynamicRecord>())
        {
            contexts.Add(new Guarded(await formulas.ContextAsync(set, record, parsed, cancellationToken), denied, hidden));
        }

        return contexts;
    }

    private async Task<bool> ReadsAsync(DynamicPropertyDefinition property, CancellationToken cancellationToken) =>
        property.ReadPermission is not { Length: > 0 } permission || await HoldsAsync(permission, cancellationToken);

    // the fields of every schema ask the same few permissions again and again: once per request (the source is scoped)
    private readonly Dictionary<string, bool> _held = new(StringComparer.Ordinal);

    private async Task<bool> HoldsAsync(string permission, CancellationToken cancellationToken)
    {
        if (!_held.TryGetValue(permission, out var held))
        {
            _held[permission] = held = await permissions.IsGrantedAsync(permission, cancellationToken);
        }

        return held;
    }

    // each set a path passes through (the owner, the targets of references it follows) must be readable; the rest the evaluation says
    private async Task<bool> AllowedAsync(DynamicSetModel set, FormulaPath path, CancellationToken cancellationToken)
    {
        var definition = set.Definition(set.Schema.CurrentVersion);
        var i = 0;
        if (path.IsOwner)
        {
            if (OwnerRules.Belongs(definition) is not { Reference: not null } belongs)
            {
                return true;
            }

            if (!await ReadsAsync(belongs, cancellationToken) || !await GrantedAsync(belongs.Reference.Target, cancellationToken))
            {
                return false;
            }

            if (runtime.Current.Find(belongs.Reference.Target) is not { } owner)
            {
                return await CompiledReadsAsync(belongs.Reference.Target, path, 1, cancellationToken);
            }

            (definition, i) = (owner.Definition(owner.Schema.CurrentVersion), 1);
        }

        for (; i < path.Segments.Count - 1; i++)
        {
            if (definition.Properties.FirstOrDefault(p => p.Name.Equals(path.Segments[i], StringComparison.OrdinalIgnoreCase)) is not
                { Type: DynamicPropertyType.Reference, Reference: not null } reference)
            {
                return true;
            }

            if (!await GrantedAsync(reference.Reference.Target, cancellationToken))
            {
                return false;
            }

            if (runtime.Current.Find(reference.Reference.Target) is not { } next)
            {
                return await CompiledReadsAsync(reference.Reference.Target, path, i + 1, cancellationToken);
            }

            definition = next.Definition(next.Schema.CurrentVersion);
        }

        return true;
    }

    // a compiled record answers the member a path ends with: one the user may read through its set
    private async Task<bool> CompiledReadsAsync(string target, FormulaPath path, int at, CancellationToken cancellationToken) =>
        at != path.Segments.Count - 1 || registry.Find(target) is not { } set || (await MappingEvaluator.MembersAsync(services, set, cancellationToken)).Contains(path.Segments[at]);

    private async Task<bool> GrantedAsync(string set, CancellationToken cancellationToken) =>
        (runtime.Current.Find(set)?.ClrType ?? registry.Find(set)?.EntityType) is not { } type || registry.Find(type)?.Permission is not { } permission
        || await HoldsAsync(permission, cancellationToken);

    private sealed class Guarded(IFormulaContext inner, HashSet<FormulaPath> denied, HashSet<string> hidden) : IFormulaContext
    {
        public object? Value(FormulaPath path, FormulaScope scope) =>
            denied.Contains(path) ? throw new FormulaException(FormulaErrorKind.UnknownName, $"{{{path.Text}}} cannot be read.") : inner.Value(path, scope);

        public object? Constant(string name, DateOnly at) => inner.Constant(name, at);

        public IReadOnlyList<object?> Children(string set, string? member, FormulaScope scope) =>
            hidden.Contains(set) ? throw new FormulaException(FormulaErrorKind.UnknownName, $"The records of {set} cannot be read.") : inner.Children(set, member, scope);
    }
}
