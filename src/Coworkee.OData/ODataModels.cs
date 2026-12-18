using System.Collections.Concurrent;
using Coworkee.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.OData.Edm;

namespace Coworkee.OData;

/// <summary>The EDM model of each route, built once per <see cref="ODataEntityRegistry.Version"/> from the same registry: the routes differ in names only.</summary>
internal sealed class ODataModels(
    IServiceProvider services, ODataRoutes routes, ODataEntityRegistry registry, Computed.ODataComputedProperties computed, IOptions<CoworkeeODataOptions> options)
{
    private readonly Lock _gate = new();
    private volatile Built _built = new(registry.Version);

    public IEdmModel Of(ODataRouteProfile profile)
    {
        // the default model finds the hidden properties a shared base keeps (SharedHidden), which every route denies
        if (profile != routes.Default)
        {
            _ = Of(routes.Default);
        }

        var built = _built;
        if (built.Version != registry.Version)
        {
            // a set was added, replaced or removed at runtime: the models of the version before stay with the requests that hold them. Under the
            // lock, so two callers of one version get the same models; the version is read before the sets (Build), never after.
            lock (_gate)
            {
                if (_built.Version != registry.Version)
                {
                    _built = new Built(registry.Version);
                }

                built = _built;
            }
        }

        return built.Models.GetOrAdd(profile.Prefix, _ => new Lazy<IEdmModel>(() => Build(profile))).Value;
    }

    /// <summary>The model of the route with the prefix; the default model for null.</summary>
    public IEdmModel Of(string? prefix) =>
        Of(prefix is null ? routes.Default : routes.Find(prefix) ?? throw new InvalidOperationException($"There is no OData route {prefix}."));

    private IEdmModel Build(ODataRouteProfile profile)
    {
        var isDefault = profile == routes.Default;
        var logger = services.GetService<ILoggerFactory>()?.CreateLogger<CoworkeeODataModule>();
        if (!options.Value.ModelFromEntityFramework)
        {
            return ODataModel.Build(profile, registry, computed, null, isDefault, logger);
        }

        using var scope = services.CreateScope();
        return ODataModel.Build(profile, registry, computed, type => scope.ServiceProvider.DbContextFor(type).Model.FindEntityType(type), isDefault, logger);
    }

    private sealed class Built(long version)
    {
        public long Version { get; } = version;

        public ConcurrentDictionary<string, Lazy<IEdmModel>> Models { get; } = new(StringComparer.OrdinalIgnoreCase);
    }
}
