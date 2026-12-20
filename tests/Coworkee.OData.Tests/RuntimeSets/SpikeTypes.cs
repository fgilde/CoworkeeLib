using System.Reflection;
using System.Reflection.Emit;
using Coworkee.Domain;

namespace Coworkee.OData.Tests.RuntimeSets;

/// <summary>
/// Spike of the dynamic entities (plan part 1, task 1): an entity class emitted while the app runs, with the base members of a compiled entity
/// (<see cref="AuditedEntity"/>, <see cref="IMultiTenant"/>, <see cref="ISoftDelete"/>), one auto property per column and the attributes the pipeline
/// reads by reflection.
/// </summary>
internal static class SpikeTypes
{
    private static int _assemblies;

    /// <param name="collectible">An assembly the runtime may unload once nothing holds its types (the spike measures whether that ever happens).</param>
    public static Type Emit(string name, IReadOnlyList<(string Name, Type Type)> properties, bool collectible = false)
    {
        // not "Coworkee.*": the import reads that prefix as a set of the library
        var assembly = AssemblyBuilder.DefineDynamicAssembly(
            new AssemblyName("DynamicEntities.Spike" + Interlocked.Increment(ref _assemblies)), collectible ? AssemblyBuilderAccess.RunAndCollect : AssemblyBuilderAccess.Run);
        var type = assembly.DefineDynamicModule("main").DefineType(
            "Coworkee.Dynamic." + name, TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.Class, typeof(AuditedEntity), [typeof(IMultiTenant), typeof(ISoftDelete)]);
        type.SetCustomAttribute(new CustomAttributeBuilder(typeof(RealtimeAttribute).GetConstructor([typeof(string)])!, [ODataApp.ViewGadgets]));
        type.DefineDefaultConstructor(MethodAttributes.Public);

        Property(type, nameof(IMultiTenant.TenantId), typeof(Guid));
        Property(type, nameof(ISoftDelete.IsDeleted), typeof(bool));
        Property(type, nameof(ISoftDelete.DeletedAt), typeof(DateTimeOffset?));
        Property(type, nameof(ISoftDelete.DeletedBy), typeof(Guid?));
        foreach (var (property, clr) in properties)
        {
            var built = Property(type, property, clr);
            if (clr == typeof(string))
            {
                // Nextended's facet builder declares a facet per [ProvideFacet] member
                built.SetCustomAttribute(new CustomAttributeBuilder(typeof(Nextended.Core.Facets.ProvideFacetAttribute).GetConstructor(Type.EmptyTypes)!, []));
            }
        }

        return type.CreateType();
    }

    // virtual and final: the members of the interfaces are implemented by name
    private static PropertyBuilder Property(TypeBuilder type, string name, Type clr)
    {
        const MethodAttributes Accessor =
            MethodAttributes.Public | MethodAttributes.SpecialName | MethodAttributes.HideBySig | MethodAttributes.Virtual | MethodAttributes.Final | MethodAttributes.NewSlot;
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
}
