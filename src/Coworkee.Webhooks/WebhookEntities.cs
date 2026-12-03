using System.Reflection;
using Coworkee.Infrastructure.Persistence;
using Coworkee.OData;
using Microsoft.Extensions.Options;

namespace Coworkee.Webhooks;

/// <summary>
/// The entity types whose changes become webhook events: those named with Entity&lt;T&gt;, with AddAllEntities every set of the app and every watched set,
/// less the excluded ones.
/// </summary>
internal sealed class WebhookEntities(IOptions<WebhookOptions> options, ODataEntityRegistry registry, IEnumerable<RealtimeEntityRegistration> realtime)
{
    private IReadOnlySet<Type>? _watched;
    private IReadOnlySet<Type>? _types;

    /// <summary>Sets watched with AddRealtimeWatch: their changes come from the watch, not from the app's saves.</summary>
    public IReadOnlySet<Type> Watched => _watched ??= realtime.Where(r => r.Watched && IsEventSource(r.EntityType)).Select(r => r.EntityType).ToHashSet();

    public IReadOnlySet<Type> Types => _types ??= Resolve();

    private HashSet<Type> Resolve()
    {
        var code = options.Value;
        var types = new HashSet<Type>(code.Entities);
        if (code.AllEntities)
        {
            types.UnionWith(registry.Entities.Select(e => e.EntityType).Where(t => !IsLibrary(t) && IsEventSource(t)));
            types.UnionWith(Watched);
        }

        types.ExceptWith(code.Excluded);
        return types;
    }

    // the library's own sets (users, files, audit entries): every library assembly carries this metadata (src/Directory.Build.props)
    private static bool IsLibrary(Type type) => type.Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Any(a => a.Key == "Coworkee.Library");

    // an OData set with a Guid id: events name the row by it and read it through the set
    private bool IsEventSource(Type type) => registry.Find(type) is not null && type.GetProperty("Id")?.PropertyType == typeof(Guid);
}
