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
/// <see cref="SensitiveAttribute"/>, <see cref="ClientEntityAttribute"/>).
/// </summary>
/// <remarks>
/// An emitted type is never unloaded (EF, MVC and OData keep types for the life of the process), so a type is made only when the shape changed:
/// <see cref="DynamicSetModel.ShapeHash"/> covers the key, the members with their types, the attributes and the same of every schema reached through
/// navigations. A schema whose hash is the one it has in the snapshot before keeps its type; titles, rules, indexes and new versions without a new
/// column change nothing. Ceiling: a shape that comes back after another one (A, B, A) is emitted again, as is every shape after a restart.
/// </remarks>
public static class DynamicTypeBuilder
{
    public const string Namespace = "Coworkee.Dynamic";

    /// <summary>Not <c>Coworkee.*</c>: the import reads that prefix as a set of the library.</summary>
    public const string AssemblyPrefix = "DynamicEntities.S";

    private const MethodAttributes Accessor = MethodAttributes.Public | MethodAttributes.SpecialName | MethodAttributes.HideBySig;

    /// <summary>
    /// The snapshot of <paramref name="published"/> (each schema with all its versions). A schema whose columns or definitions cannot be read, or were
    /// written by a newer library, is left out and named in <see cref="DynamicModelSnapshot.Failures"/>; the others are built without it.
    /// </summary>
    public static DynamicModelSnapshot Build(
        IReadOnlyList<(DynamicSchema Schema, IReadOnlyList<DynamicSchemaVersion> Versions)> published, DynamicModelSnapshot previous, long generation)
    {
        var failures = new List<DynamicSetFailure>();
        var plans = new Dictionary<string, Plan>(StringComparer.OrdinalIgnoreCase);
        foreach (var (schema, versions) in published)
        {
            try
            {
                plans[schema.Key] = Read(schema, versions);
            }
            catch (DynamicDefinitionNewerException)
            {
                failures.Add(new(schema.Key, DynamicDefinitionRules.Newer));
            }
            catch (Exception e) when (e is JsonException or ArgumentException)
            {
                failures.Add(new(schema.Key, new Error(DynamicDefinitionRules.DefinitionInvalid, $"The schema '{schema.Key}' cannot be read: {e.Message}", ErrorKind.Validation)));
            }
        }

        foreach (var plan in plans.Values)
        {
            plan.Describe(plans);
        }

        foreach (var plan in plans.Values)
        {
            plan.Hash = Hash(plan, plans);
            plan.Type = previous.Sets.FirstOrDefault(s => s.Schema.Key == plan.Schema.Key && s.ShapeHash == plan.Hash)?.ClrType;
        }

        Emit([.. plans.Values.Where(p => p.Type is null)], plans);

        var sets = new List<DynamicSetModel>();
        foreach (var plan in plans.Values.OrderBy(p => p.Depth(plans)).ThenBy(p => p.Schema.Key, StringComparer.Ordinal))
        {
            var set = new DynamicSetModel(plan.Schema, plan.Versions, plan.Type!, plan.Hash, plan.Members) { Columns = plan.Columns, Definitions = plan.Definitions };
            DynamicRecord.Describe(set.ClrType, new(plan.Schema.Key, plan.Schema.CurrentVersion, plan.Definitions.Keys.ToDictionary(
                version => version,
                version => (IReadOnlyDictionary<string, PropertyInfo>)set.Names(version).ToDictionary(n => n.Key, n => set.ClrType.GetProperty(n.Value)!, StringComparer.OrdinalIgnoreCase))));
            sets.Add(set);
        }

        return new(generation, sets) { Failures = failures };
    }

    private static Plan Read(DynamicSchema schema, IReadOnlyList<DynamicSchemaVersion> versions)
    {
        var definitions = versions.ToDictionary(v => v.Number, v => DynamicDefinitionJson.Parse(v.Definition));
        if (definitions.Values.FirstOrDefault(d => d.IsNewer) is { } newer)
        {
            throw new DynamicDefinitionNewerException(newer.Format);
        }

        return definitions.TryGetValue(schema.CurrentVersion, out var current)
            ? new Plan(schema, versions, DynamicDefinitionJson.ParseColumns(schema.Columns), definitions, current)
            : throw new ArgumentException($"It has no version {schema.CurrentVersion}.");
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
                    open.Push(plans[navigation.Target]);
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

        var name = AssemblyPrefix + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Concat(plans.Select(p => p.Hash)))))[..16];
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
            plan.Type = builders[plan.Schema.Key].CreateType();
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

    /// <summary>What is known of a schema before its type exists.</summary>
    private sealed class Plan(
        DynamicSchema schema, IReadOnlyList<DynamicSchemaVersion> versions, IReadOnlyList<DynamicColumn> columns, Dictionary<int, DynamicSchemaDefinition> definitions,
        DynamicSchemaDefinition current)
    {
        public DynamicSchema Schema => schema;

        public IReadOnlyList<DynamicSchemaVersion> Versions => versions;

        public IReadOnlyList<DynamicColumn> Columns => columns;

        public Dictionary<int, DynamicSchemaDefinition> Definitions => definitions;

        public IReadOnlyDictionary<Guid, string> Members { get; } = DynamicColumnPlan.Members(columns, current);

        public List<Scalar> Scalars { get; } = [];

        public List<Navigation> Navigations { get; } = [];

        public string Permission { get; private set; } = "";

        /// <summary>Everything that decides the type, without the schemas it refers to.</summary>
        public string Shape { get; private set; } = "";

        public string Hash { get; set; } = "";

        public Type? Type { get; set; }

        /// <summary>The schema this one belongs to, when it is among <paramref name="plans"/>.</summary>
        public Plan? Owner(Dictionary<string, Plan> plans) =>
            columns.FirstOrDefault(c => c.BelongsTo && Members.ContainsKey(c.Id))?.Target is { } target ? plans.GetValueOrDefault(target) : null;

        public int Depth(Dictionary<string, Plan> plans)
        {
            var depth = 0;
            for (var owner = Owner(plans); owner is not null && depth < plans.Count; owner = owner.Owner(plans))
            {
                depth++;
            }

            return depth;
        }

        /// <summary>The members in the order of the columns. A navigation exists to a schema of this build, from a column the current version uses.</summary>
        public void Describe(Dictionary<string, Plan> plans)
        {
            foreach (var column in columns)
            {
                if (!Members.TryGetValue(column.Id, out var member))
                {
                    continue;
                }

                // what any version called sensitive stays masked: the column holds the values of all versions
                var sensitive = definitions.Values.SelectMany(d => d.Properties).Any(p => p.ColumnId == column.Id && p.Sensitive);
                if (!column.BelongsTo)
                {
                    var names = DynamicNames.Columns(member, column.Type);
                    Scalars.Add(new(names[0], DynamicClrTypes.Of(column.Type), sensitive));
                    if (column.Type == DynamicPropertyType.Money)
                    {
                        Scalars.Add(new(names[1], typeof(string), sensitive));
                    }
                }

                if (column.Type == DynamicPropertyType.Reference && column.Target is { } target && plans.TryGetValue(target, out var to)
                    && current.Properties.Any(p => p.ColumnId == column.Id))
                {
                    Navigations.Add(new(member, to.Schema.Key));
                }
            }

            // with the owner's permissions the records are sent to whoever may see the owner's
            var holder = this;
            for (var n = 0; holder.Schema.PermissionMode == DynamicPermissionMode.Owner && holder.Owner(plans) is { } owner && n < plans.Count; n++)
            {
                holder = owner;
            }

            Permission = DynamicEntitiesPermissions.View(holder.Schema.Key);
            Shape = $"{schema.Key}|{Permission}|{schema.LocalCopies}|{string.Join(',', Scalars.Select(s => $"{s.Name}:{s.Type}:{s.Sensitive}"))}|{string.Join(',', Navigations.Select(n => $"{n.Name}>{n.Target}"))}";
        }
    }
}
