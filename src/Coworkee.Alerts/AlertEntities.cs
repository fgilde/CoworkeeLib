using System.Reflection;
using Coworkee.OData;
using Microsoft.Extensions.Options;

namespace Coworkee.Alerts;

/// <summary>The entity sets rules may watch: those named with Entity&lt;T&gt;, with AddAllEntities every set of the app with a Guid id, less the excluded ones.</summary>
internal sealed class AlertEntities(IOptions<AlertOptions> options, ODataEntityRegistry registry)
{
    private IReadOnlyList<ODataEntityRegistration>? _sets;

    public IReadOnlyList<ODataEntityRegistration> Sets => _sets ??= Resolve();

    /// <summary>The set of that name (or entity type name) when rules may watch it.</summary>
    public ODataEntityRegistration? Find(string name) =>
        Sets.FirstOrDefault(s => string.Equals(s.EntitySet, name, StringComparison.OrdinalIgnoreCase))
        ?? Sets.FirstOrDefault(s => string.Equals(s.EntityType.Name, name, StringComparison.Ordinal));

    private List<ODataEntityRegistration> Resolve()
    {
        var code = options.Value;
        var types = new HashSet<Type>(code.Entities);
        if (code.AllEntities)
        {
            types.UnionWith(registry.Entities.Select(e => e.EntityType).Where(t => !IsLibrary(t)));
        }

        types.ExceptWith(code.Excluded);
        return [.. types.Where(t => t.GetProperty("Id")?.PropertyType == typeof(Guid)).Select(registry.Find).OfType<ODataEntityRegistration>().OrderBy(s => s.EntitySet, StringComparer.Ordinal)];
    }

    // the library's own sets (users, files, audit entries): every library assembly carries this metadata (src/Directory.Build.props)
    private static bool IsLibrary(Type type) => type.Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Any(a => a.Key == "Coworkee.Library");
}
