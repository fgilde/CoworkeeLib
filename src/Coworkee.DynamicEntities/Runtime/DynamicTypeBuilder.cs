using System.Collections.Concurrent;
using System.Reflection;
using System.Reflection.Emit;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Core.Results;
using Coworkee.Domain;
using Coworkee.DynamicEntities.Domain;

namespace Coworkee.DynamicEntities.Runtime;

/// <summary>
/// Makes the record types of the published schemas: a class <c>Coworkee.Dynamic.&lt;Key&gt;</c> derived from <see cref="DynamicRecord"/> with one member
/// per column of the schema's table, the navigations to other schemas and the attributes the library reads by reflection (<see cref="RealtimeAttribute"/>,
/// <see cref="SensitiveAttribute"/>, <see cref="ClientEntityAttribute"/>) and the facets of the properties that have one (registered with Nextended's
/// FacetRegistry, as [ProvideFacet] would declare them).
/// </summary>
/// <remarks>
/// An emitted type is never unloaded (EF, MVC and OData keep types for the life of the process), so a type is made only when the shape changed:
/// <see cref="DynamicSetModel.ShapeHash"/> covers the key, the members with their types, the attributes and the same of every schema reached through
/// navigations. A schema whose hash is the one it has in the snapshot before keeps its type; titles, rules, indexes and new versions without a new
/// column change nothing. Ceiling: a shape that comes back after another one (A, B, A) is emitted again, as is every shape after a restart.
/// </remarks>
internal static class DynamicTypeBuilder
{
    public const string Namespace = "Coworkee.Dynamic";

    /// <summary>Not <c>Coworkee.*</c>: the import reads that prefix as a set of the library.</summary>
    public const string AssemblyPrefix = "DynamicEntities.S";

    private const MethodAttributes Accessor = MethodAttributes.Public | MethodAttributes.SpecialName | MethodAttributes.HideBySig;

    private static int _assemblies;

    /// <summary>The label of the facet of a member of a record type: the English title of its property, set when the set is registered.</summary>
    internal static readonly ConcurrentDictionary<(Type Type, string Member), string> FacetLabels = new();

    /// <summary>
    /// The snapshot of <paramref name="published"/> (each schema with all its versions). It changes nothing the app works with: the snapshot counts
    /// once <see cref="Persistence.DynamicContexts.Use"/> got it. A schema that cannot be read or mapped as it is stored, or was written by a newer
    /// library, is named in <see cref="DynamicModelSnapshot.Failures"/> and never stops the others: it stays as <paramref name="previous"/> has it
    /// (type and versions as last read) while the schemas its type refers to keep their types, else it is left out and a reference to it is its key only.
    /// </summary>
    public static DynamicModelSnapshot Build(
        IReadOnlyList<(DynamicSchema Schema, IReadOnlyList<DynamicSchemaVersion> Versions)> published, DynamicModelSnapshot previous, long generation)
    {
        var failures = new List<DynamicSetFailure>();
        var plans = new Dictionary<string, Plan>(StringComparer.OrdinalIgnoreCase);
        foreach (var (schema, versions) in published)
        {
            Plan? plan = null;
            try
            {
                plan = new Plan(schema, versions);
            }
            catch (DynamicDefinitionNewerException)
            {
                failures.Add(new(schema.Key, DynamicDefinitionRules.Newer));
            }
            catch (Exception e)
            {
                failures.Add(new(schema.Key, Invalid($"The schema '{schema.Key}' cannot be read: {e.Message}")));
            }

            plan ??= previous.ByKey(schema.Key) is { } kept ? new Plan(kept) : null;
            if (plan is not null && !plans.TryAdd(schema.Key, plan))
            {
                failures.Add(new(schema.Key, Invalid($"Another schema has the key '{schema.Key}' already.")));
            }
        }

        // a schema kept from before has the type from before, with its navigations: it stays only while every schema it refers to keeps its type.
        // Taking one out changes the shape of those that refer to it, so this is asked until nothing changes.
        for (var settled = false; !settled;)
        {
            foreach (var plan in plans.Values)
            {
                plan.Describe(plans);
            }

            foreach (var plan in plans.Values.Where(p => p.Kept is null))
            {
                plan.Hash = Hash(plan, plans);
                plan.Type = previous.ByKey(plan.Schema.Key) is { } before && before.ShapeHash == plan.Hash ? before.ClrType : null;
            }

            var stale = plans.Values.Where(p => p.Kept is not null && p.Navigations.Any(n => !plans.TryGetValue(n.Target, out var to) || to.Type is null)).ToList();
            stale.ForEach(p => plans.Remove(p.Schema.Key));
            settled = stale.Count == 0;
        }

        Emit([.. plans.Values.Where(p => p.Type is null)], plans);

        var sets = new List<DynamicSetModel>();
        foreach (var plan in plans.Values.OrderBy(p => p.Depth(plans)).ThenBy(p => p.Schema.Key, StringComparer.Ordinal))
        {
            var set = plan.Kept ?? new DynamicSetModel(
                plan.Schema, plan.Versions, plan.Type!, plan.Hash, plan.Members, plan.Columns, plan.Definitions, plan.Shape, [.. plan.Navigations.Select(n => n.Target)]);
            if (plan.Kept is null)
            {
                DynamicRecord.Describe(set, current: false);
            }

            sets.Add(set);
        }

        return new(generation, sets) { Failures = failures };

        static Error Invalid(string message) => new(DynamicDefinitionRules.DefinitionInvalid, message, ErrorKind.Validation);
    }

    // the own shape of the schema and of everything its navigations reach, so a type never refers to a type of a shape before; schemas may refer to
    // each other and to themselves
    private static string Hash(Plan plan, Dictionary<string, Plan> plans)
    {
        var reached = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var open = new Stack<Plan>([plan]);
        while (open.TryPop(out var next))
        {
            if (reached.TryAdd(next.Schema.Key, next.Shape))
            {
                foreach (var navigation in next.Navigations)
                {
                    if (plans.TryGetValue(navigation.Target, out var to))
                    {
                        open.Push(to);
                    }
                }
            }
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(plan.Schema.Key + "\n" + string.Join('\n', reached.Values))))[..32];
    }

    // all new types of one build in one assembly: they may refer to each other
    private static void Emit(IReadOnlyList<Plan> plans, Dictionary<string, Plan> all)
    {
        if (plans.Count == 0)
        {
            return;
        }

        // the number: a shape that comes back, or a second host in the process, would load a second assembly of one name
        var name = $"{AssemblyPrefix}{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Concat(plans.Select(p => p.Hash)))))[..16]}_{Interlocked.Increment(ref _assemblies)}";
        // not collectible: nothing ever lets go of an entity type, and a collectible assembly could not be referred to by one that is not
        var module = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName(name), AssemblyBuilderAccess.Run).DefineDynamicModule("main");
        var builders = plans.ToDictionary(
            p => p.Schema.Key,
            p => module.DefineType($"{Namespace}.{p.Schema.Key}", TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.Class, typeof(DynamicRecord)),
            StringComparer.OrdinalIgnoreCase);
        foreach (var plan in plans)
        {
            var type = builders[plan.Schema.Key];
            type.DefineDefaultConstructor(MethodAttributes.Public);
            type.SetCustomAttribute(new(typeof(RealtimeAttribute).GetConstructor([typeof(string)])!, [plan.Permission]));
            if (plan.Schema.LocalCopies)
            {
                type.SetCustomAttribute(new(typeof(ClientEntityAttribute).GetConstructor(Type.EmptyTypes)!, []));
            }

            foreach (var member in plan.Scalars)
            {
                var property = Property(type, member.Name, member.Type);
                if (member.Sensitive)
                {
                    property.SetCustomAttribute(new(typeof(SensitiveAttribute).GetConstructor(Type.EmptyTypes)!, []));
                }
            }

            foreach (var navigation in plan.Navigations)
            {
                Property(type, navigation.Name, builders.TryGetValue(navigation.Target, out var emitted) ? emitted : all[navigation.Target].Type!);
            }
        }

        foreach (var plan in plans)
        {
            var type = plan.Type = builders[plan.Schema.Key].CreateType();
            // the facets of the type, as [ProvideFacet] would declare them; they are part of the shape, so a type never changes its facets
            foreach (var facet in plan.Facets)
            {
                Nextended.Core.Facets.FacetRegistry.Register(type, facet.Member, f =>
                {
                    f.Label = FacetLabels.GetValueOrDefault((type, facet.Member), facet.Member);
                    if (facet.Range is { } range)
                    {
                        f.Type = range;
                    }

                    if (facet.ValuePath is { } value)
                    {
                        (f.ValuePath, f.LabelPath, f.ValueType) = (value, $"it.{facet.Member}.{nameof(DynamicRecord.Display)}", typeof(Guid));
                    }
                });
            }
        }
    }

    private static PropertyBuilder Property(TypeBuilder type, string name, Type clr)
    {
        var field = type.DefineField("_" + name, clr, FieldAttributes.Private);
        var getter = type.DefineMethod("get_" + name, Accessor, clr, Type.EmptyTypes);
        var get = getter.GetILGenerator();
        get.Emit(OpCodes.Ldarg_0);
        get.Emit(OpCodes.Ldfld, field);
        get.Emit(OpCodes.Ret);
        var setter = type.DefineMethod("set_" + name, Accessor, null, [clr]);
        var set = setter.GetILGenerator();
        set.Emit(OpCodes.Ldarg_0);
        set.Emit(OpCodes.Ldarg_1);
        set.Emit(OpCodes.Stfld, field);
        set.Emit(OpCodes.Ret);
        var property = type.DefineProperty(name, PropertyAttributes.None, clr, null);
        property.SetGetMethod(getter);
        property.SetSetMethod(setter);
        return property;
    }

    private sealed record Scalar(string Name, Type Type, bool Sensitive);

    /// <param name="Target">The key of the schema the navigation leads to.</param>
    private sealed record Navigation(string Name, string Target);

    /// <param name="ValuePath">For a reference: the key the facet counts by (<c>CustomerId</c>, <c>OwnerId</c>); the label is the target's display.</param>
    /// <param name="Range">The range facet of a number or a date (<see cref="FacetMode.Range"/>); null: its values.</param>
    private sealed record Facet(string Member, string? ValuePath, Nextended.Core.Facets.FacetType? Range = null);

    /// <summary>What is known of a schema before its type exists.</summary>
    private sealed class Plan
    {
        private readonly DynamicSchemaDefinition? _current;

        /// <summary>
        /// Reads the schema and decides everything that depends on it alone; whatever is wrong with it is thrown here, where it stops this schema only.
        /// </summary>
        public Plan(DynamicSchema schema, IReadOnlyList<DynamicSchemaVersion> versions)
        {
            (Schema, Versions) = (schema, versions);
            if (DynamicNames.CheckSchema(schema.Key) is { } code)
            {
                throw new ArgumentException($"The key is no name of a type ({code}).");
            }

            var definitions = versions.ToDictionary(v => v.Number, v => DynamicDefinitionJson.Parse(v.Definition));
            if (definitions.Values.FirstOrDefault(d => d.IsNewer) is { } newer)
            {
                throw new DynamicDefinitionNewerException(newer.Format);
            }

            Definitions = definitions;
            _current = definitions.TryGetValue(schema.CurrentVersion, out var current) ? current : throw new ArgumentException($"It has no version {schema.CurrentVersion}.");
            Columns = DynamicDefinitionJson.ParseColumns(schema.Columns) ?? throw new JsonException("It has no columns.");
            Members = DynamicColumnPlan.Members(Columns, current);

            // every member once, and none a member every record has: a second one would hide the first, with its column
            var taken = new HashSet<string>(DynamicNames.Reserved, StringComparer.OrdinalIgnoreCase);
            foreach (var column in Columns)
            {
                if (!Members.TryGetValue(column.Id, out var member))
                {
                    continue;
                }

                // what any version called sensitive stays masked: the column holds the values of all versions
                var sensitive = definitions.Values.SelectMany(d => d.Properties).Any(p => p.ColumnId == column.Id && p.Sensitive);
                string[] names = [.. DynamicNames.Columns(member, column.Type, column.BelongsTo)];
                Scalars.AddRange(names.Select((name, index) => new Scalar(name, index == 0 ? DynamicClrTypes.Of(column.Type) : typeof(string), sensitive)));
                if ((column.Type == DynamicPropertyType.Reference ? [.. names, member] : names).FirstOrDefault(n => !taken.Add(n)) is { } twice)
                {
                    throw new ArgumentException($"Two columns give the member '{twice}', or it is a member every record has.");
                }

                // refused by the rules; a table that cannot carry the index would fail when it is made
                if (current.Properties.Any(p => p.ColumnId == column.Id && (p.Unique || p.Indexed)) && !DynamicClrTypes.CanIndex(column.Type, column.BelongsTo))
                {
                    throw new ArgumentException($"The column '{column.Name}' ({column.Type}) cannot be unique or indexed.");
                }
            }

            // every name leads to a member that exists
            _ = DynamicSetModel.NamesOf(Columns, Members, definitions);
        }

        /// <summary>The schema as the snapshot before has it: its type stays, nothing of it is decided again.</summary>
        public Plan(DynamicSetModel kept)
        {
            (Kept, Schema, Versions, Columns, Members, Definitions) = (kept, kept.Schema, kept.Versions, kept.Columns, kept.Members, kept.Definitions);
            (Type, Hash, Shape) = (kept.ClrType, kept.ShapeHash, kept.Shape);
            Navigations.AddRange(kept.Targets.Select(target => new Navigation("", target)));
        }

        public DynamicSetModel? Kept { get; }

        public DynamicSchema Schema { get; }

        public IReadOnlyList<DynamicSchemaVersion> Versions { get; }

        public IReadOnlyList<DynamicColumn> Columns { get; }

        public IReadOnlyDictionary<int, DynamicSchemaDefinition> Definitions { get; }

        public IReadOnlyDictionary<Guid, string> Members { get; }

        public List<Scalar> Scalars { get; } = [];

        public List<Navigation> Navigations { get; } = [];

        public List<Facet> Facets { get; } = [];

        public string Permission { get; private set; } = "";

        /// <summary>Everything that decides the type, without the schemas it refers to.</summary>
        public string Shape { get; private set; } = "";

        public string Hash { get; set; } = "";

        public Type? Type { get; set; }

        /// <summary>The schema this one belongs to, when it is among <paramref name="plans"/>.</summary>
        public Plan? Owner(Dictionary<string, Plan> plans) =>
            Columns.FirstOrDefault(c => c.BelongsTo && Members.ContainsKey(c.Id))?.Target is { } target ? Target(plans, target) : null;

        public int Depth(Dictionary<string, Plan> plans)
        {
            var depth = 0;
            for (var owner = Owner(plans); owner is not null && depth < plans.Count; owner = owner.Owner(plans))
            {
                depth++;
            }

            return depth;
        }

        /// <summary>
        /// What depends on the other schemas: a navigation exists to a schema of this build, from a column the current version uses, and the
        /// permission may be the owner's. Asked again when a schema left the build.
        /// </summary>
        public void Describe(Dictionary<string, Plan> plans)
        {
            if (_current is not { } current)
            {
                return;
            }

            Navigations.Clear();
            Navigations.AddRange(Columns
                .Where(c => c.Type == DynamicPropertyType.Reference && c.Target is not null && Members.ContainsKey(c.Id) && current.Properties.Any(p => p.ColumnId == c.Id))
                .Where(c => Target(plans, c.Target!) is not null)
                .Select(c => new Navigation(Members[c.Id], c.Target!)));

            // with the owner's permissions the records are sent to whoever may see the owner's
            var holder = this;
            for (var n = 0; holder.Schema.PermissionMode == DynamicPermissionMode.Owner && holder.Owner(plans) is { } owner && n < plans.Count; n++)
            {
                holder = owner;
            }

            // the properties with a facet; a reference only while its navigation exists (the label is read through it)
            Facets.Clear();
            foreach (var property in current.Properties.Where(p => p.Facet != FacetMode.Off && p.Type != DynamicPropertyType.Files && p.ColumnId is { } id && Members.ContainsKey(id)))
            {
                var member = Members[property.ColumnId!.Value];
                if (property.Type != DynamicPropertyType.Reference)
                {
                    Facets.Add(new(member, null, property.Facet != FacetMode.Range ? null
                        : property.Type is DynamicPropertyType.Date or DynamicPropertyType.DateTime ? Nextended.Core.Facets.FacetType.DateRange : Nextended.Core.Facets.FacetType.Range));
                }
                else if (Navigations.Exists(n => n.Name == member))
                {
                    Facets.Add(new(member, property.Reference!.BelongsTo ? nameof(DynamicRecord.OwnerId) : member + DynamicNames.KeySuffix));
                }
            }

            Permission = DynamicEntitiesPermissions.View(holder.Schema.Key);
            Shape = $"{Schema.Key}|{Permission}|{Schema.LocalCopies}|{string.Join(',', Scalars.Select(s => $"{s.Name}:{s.Type}:{s.Sensitive}"))}|{string.Join(',', Navigations.Select(n => $"{n.Name}>{n.Target}"))}"
                + $"|{string.Join(',', Facets.Select(f => $"{f.Member}:{f.ValuePath}:{f.Range}"))}";
        }

        // a reference names its target by the exact key
        private static Plan? Target(Dictionary<string, Plan> plans, string key) => plans.TryGetValue(key, out var plan) && plan.Schema.Key == key ? plan : null;
    }
}
