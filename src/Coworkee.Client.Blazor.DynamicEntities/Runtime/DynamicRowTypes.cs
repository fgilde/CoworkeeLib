using System.Collections.Concurrent;
using System.Reflection;
using System.Reflection.Emit;
using Coworkee.Contracts.DynamicEntities;

namespace Coworkee.Client.Blazor.DynamicEntities.Runtime;

/// <summary>
/// The row types of the schemas, emitted in the browser: a class <c>Coworkee.Dynamic.&lt;Key&gt;</c> derived from <see cref="DynamicRow"/> with one
/// member per member of the server's record type the user may read, so <c>CoworkeeDataTable&lt;T&gt;</c> and the object editor work on it as on a
/// compiled row type. A reference has its key (<c>NameId</c>) and a navigation (<c>Name</c>, a <see cref="DynamicRowTitle"/>) a list can expand.
/// </summary>
/// <remarks>
/// A type is kept per shape (the key and its members with their types): an unchanged schema keeps its type, also when titles or rules change. The full
/// name has no random part and is the same in every session (the snapshot of a local copy is keyed by it); two shapes of one schema live in
/// two assemblies. Ceiling: a type is never unloaded, one small type stays per shape a session saw.
/// </remarks>
public sealed class DynamicRowTypes
{
    public const string Namespace = "Coworkee.Dynamic";

    private const MethodAttributes Accessor = MethodAttributes.Public | MethodAttributes.SpecialName | MethodAttributes.HideBySig;

    private static int _assemblies;

    private readonly ConcurrentDictionary<string, Type> _types = new(StringComparer.Ordinal);

    public Type For(DynamicSchemaDescriptionDto schema)
    {
        var members = Members(schema);
        return _types.GetOrAdd($"{schema.Key}|{string.Join(',', members.Select(m => $"{m.Name}:{m.Type}"))}", _ => Emit(schema.Key, members));
    }

    /// <summary>The members a row type adds to <see cref="DynamicRow"/>, by name: those of every version, as a row can be of any of them.</summary>
    public static IReadOnlyList<(string Name, Type Type)> Members(DynamicSchemaDescriptionDto schema)
    {
        var columns = schema.Columns.ToDictionary(c => c.Id);
        var members = new SortedDictionary<string, Type>(StringComparer.Ordinal);
        foreach (var version in schema.Versions)
        {
            foreach (var property in version.Definition.Properties)
            {
                // "belongs to" has its value in OwnerId, files have none
                if (!version.Members.TryGetValue(property.Id, out var member) || typeof(DynamicRow).GetProperty(member) is not null)
                {
                    continue;
                }

                var type = property.ColumnId is { } id && columns.TryGetValue(id, out var column) ? column.Type : property.Type;
                members[member] = DynamicClrTypes.Of(type);
                if (type == DynamicPropertyType.Money)
                {
                    members[member + DynamicNames.CurrencySuffix] = typeof(string);
                }
                else if (type == DynamicPropertyType.Reference && Navigation(member) is { } navigation)
                {
                    members[navigation] = typeof(DynamicRowTitle);
                }
            }
        }

        return [.. members.Select(m => (m.Key, m.Value))];
    }

    /// <summary>The navigation next to the key of a reference (<c>CustomerId</c>: <c>Customer</c>).</summary>
    public static string? Navigation(string keyMember) =>
        keyMember.EndsWith(DynamicNames.KeySuffix, StringComparison.Ordinal) && keyMember.Length > DynamicNames.KeySuffix.Length ? keyMember[..^DynamicNames.KeySuffix.Length] : null;

    private static Type Emit(string key, IReadOnlyList<(string Name, Type Type)> members)
    {
        // one assembly per type: two shapes of a schema have the same full name
        var assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName($"DynamicRows.{key}.{Interlocked.Increment(ref _assemblies)}"), AssemblyBuilderAccess.Run);
        var type = assembly.DefineDynamicModule("Rows").DefineType($"{Namespace}.{key}", TypeAttributes.Public | TypeAttributes.Class | TypeAttributes.Sealed, typeof(DynamicRow));
        type.DefineDefaultConstructor(MethodAttributes.Public);
        foreach (var (name, memberType) in members)
        {
            var field = type.DefineField($"<{name}>k__BackingField", memberType, FieldAttributes.Private);
            var getter = type.DefineMethod($"get_{name}", Accessor, memberType, Type.EmptyTypes);
            var get = getter.GetILGenerator();
            get.Emit(OpCodes.Ldarg_0);
            get.Emit(OpCodes.Ldfld, field);
            get.Emit(OpCodes.Ret);
            var setter = type.DefineMethod($"set_{name}", Accessor, null, [memberType]);
            var set = setter.GetILGenerator();
            set.Emit(OpCodes.Ldarg_0);
            set.Emit(OpCodes.Ldarg_1);
            set.Emit(OpCodes.Stfld, field);
            set.Emit(OpCodes.Ret);
            var property = type.DefineProperty(name, PropertyAttributes.None, memberType, null);
            property.SetGetMethod(getter);
            property.SetSetMethod(setter);
        }

        return type.CreateType();
    }
}
