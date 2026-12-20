using System.Reflection;
using Coworkee.OData;
using Microsoft.Extensions.Options;

namespace Coworkee.Alerts;

/// <summary>The entity sets rules may watch: those named with Entity&lt;T&gt;, with AddAllEntities every set of the app with a Guid id, less the excluded ones.</summary>
internal sealed class AlertEntities(IOptions<AlertOptions> options, ODataEntityRegistry registry)
{
    // built from the sets of one registry version; sets are added, replaced and removed while the app runs (ODataRuntime.ApplyAsync)
    private volatile Resolved? _sets;

    public IReadOnlyList<ODataEntityRegistration> Sets
    {
        get
        {
            // the version first, then the sets: a change in between is found at the next read
            var version = registry.Version;
            if (_sets is not { } sets || sets.Version != version)
            {
                _sets = sets = new Resolved(version, Resolve());
            }

            return sets.Sets;
        }
    }

    /// <summary>The set of that name (or entity type name) when rules may watch it.</summary>
    public ODataEntityRegistration? Find(string name) =>
        Sets.FirstOrDefault(s => string.Equals(s.EntitySet, name, StringComparison.OrdinalIgnoreCase))
        ?? Sets.FirstOrDefault(s => string.Equals(s.EntityType.Name, name, StringComparison.Ordinal));

    /// <summary>
    /// The set a saved row counts as, when rules may watch it: the set of its type, or the set its type had before a replace when a set of that
    /// name is still there (a save that began on the type before).
    /// </summary>
    public ODataEntityRegistration? SetOf(Type type) =>
        registry.Find(type) is { } known ? Sets.FirstOrDefault(s => string.Equals(s.EntitySet, known.EntitySet, StringComparison.OrdinalIgnoreCase)) : null;

    private List<ODataEntityRegistration> Resolve()
    {
        var code = options.Value;
        var types = new HashSet<Type>(code.Entities);
        if (code.AllEntities)
        {
            types.UnionWith(registry.Entities.Select(e => e.EntityType).Where(t => !IsLibrary(t)));
        }

        types.ExceptWith(code.Excluded);
        return [.. types.Where(t => t.GetProperty("Id")?.PropertyType == typeof(Guid)).Select(registry.FindSet).OfType<ODataEntityRegistration>().OrderBy(s => s.EntitySet, StringComparer.Ordinal)];
    }

    // the library's own sets (users, files, audit entries): every library assembly carries this metadata (src/Directory.Build.props)
    private static bool IsLibrary(Type type) => type.Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Any(a => a.Key == "Coworkee.Library");

    private sealed record Resolved(long Version, IReadOnlyList<ODataEntityRegistration> Sets);
}
