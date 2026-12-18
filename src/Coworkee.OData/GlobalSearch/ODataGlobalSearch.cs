using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.ExceptionServices;
using Coworkee.Application.GlobalSearch;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.OData.GlobalSearch;

/// <summary>The global search of a set whose type is only known while the app runs (a set added with <see cref="ODataRuntime.ApplyAsync"/>).</summary>
public static class ODataGlobalSearch
{
    /// <summary>
    /// The provider AddGlobalSearch registers for a set of the app's code, for the set that has <paramref name="entityType"/> now: same permission,
    /// organisation and row filters as its OData list. It searches the fields the set declares (<see cref="ODataRuntimeSet.Search"/>), the first one
    /// is the title, and a hit opens <paramref name="page"/> searched for its title. Hand it out through an <see cref="IGlobalSearchProviderSource"/>
    /// and build it again when the set gets another type.
    /// </summary>
    /// <exception cref="InvalidOperationException">No set has the type, the set declares no search fields, or one of them is no string.</exception>
    public static IGlobalSearchProvider Provider(IServiceProvider services, Type entityType, string group, string icon, string page)
    {
        try
        {
            return (IGlobalSearchProvider)typeof(ODataGlobalSearch).GetMethod(nameof(Create), BindingFlags.NonPublic | BindingFlags.Static)!
                .MakeGenericMethod(entityType)
                .Invoke(null, [services.GetRequiredService<ODataEntityRegistry>(), group, icon, page])!;
        }
        catch (TargetInvocationException exception) when (exception.InnerException is { } inner)
        {
            ExceptionDispatchInfo.Capture(inner).Throw();
            throw;
        }
    }

    private static ODataSearchProvider<T> Create<T>(ODataEntityRegistry registry, string group, string icon, string page)
        where T : class
    {
        if (registry.FindSet(typeof(T)) is null)
        {
            throw new InvalidOperationException($"{typeof(T).Name} is searched globally but no entity set has it.");
        }

        if (registry.EntitySearchFields(typeof(T)) is not { Length: > 0 } declared)
        {
            throw new InvalidOperationException($"The global search of {typeof(T).Name} needs at least one field: declare the search fields of its set.");
        }

        var fields = declared.OfType<Expression<Func<T, string?>>>().ToArray();
        if (fields.Length != declared.Length)
        {
            throw new InvalidOperationException($"The global search of {typeof(T).Name} reads string properties only: one of the search fields of its set is none.");
        }

        var options = new ODataSearchOptions<T>().Fields(fields).Group(group).Icon(icon).Page(page);
        return new ODataSearchProvider<T>(registry, options);
    }
}
