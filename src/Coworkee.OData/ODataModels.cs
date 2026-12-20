using System.Collections.Concurrent;
using Coworkee.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.OData.Edm;

namespace Coworkee.OData;

/// <summary>
/// The EDM model of each route, built once per <see cref="ODataEntityRegistry.Version"/> from one state of the registry: the routes differ in names
/// only. The models of the startup's sets are built when one is first asked for, and from then on the registry takes changes through
/// <see cref="Publish"/> only, which builds all models before the sets are shown: no reader ever finds sets whose models are not built.
/// </summary>
internal sealed class ODataModels(
    IServiceProvider services, ODataRoutes routes, ODataEntityRegistry registry, Computed.ODataComputedProperties computed, IOptions<CoworkeeODataOptions> options)
{
    private readonly Lock _gate = new();
    private volatile Built? _built;

    public IEdmModel Of(ODataRouteProfile profile) => Model(Current(), profile);

    /// <summary>The model of the route with the prefix; the default model for null.</summary>
    public IEdmModel Of(string? prefix) =>
        Of(prefix is null ? routes.Default : routes.Find(prefix) ?? throw new InvalidOperationException($"There is no OData route {prefix}."));

    /// <summary>
    /// The default route's model (CLR names) built from the same sets as <paramref name="model"/>, a model of any route: what reads CLR names inside
    /// a request reads them with the sets the request was routed by, not with those of a change since.
    /// </summary>
    public static IEdmModel DefaultOf(IEdmModel model) => model.GetAnnotationValue<DefaultModel>(model)?.Model ?? model;

    /// <summary>
    /// The sets of <paramref name="changed"/> (a detached copy of the registry with a change made at runtime) become the registry's, with their
    /// models: every route's model is built first, so sets that do not build throw here and nothing has changed. Readers see the sets before or
    /// after, never between, and never wait for a model.
    /// </summary>
    public void Publish(ODataEntityRegistry changed)
    {
        var next = new Built(changed, computed.Collect(changed));
        foreach (var profile in routes.Profiles)
        {
            Model(next, profile);
        }

        lock (_gate)
        {
            // sets, computed properties and models are one step; a reader between two of these lines has the models before, whole
            computed.Publish(next.Computed, () => registry.Adopt(changed));
            _built = next;
        }
    }

    private Built Current()
    {
        if (_built is { } built)
        {
            return built;
        }

        lock (_gate)
        {
            if (_built is null)
            {
                // the first model: the registry stops taking changes of its own before the one state is read that the models are built from
                registry.Serve();
                var sets = registry.Detach();
                _built = new Built(sets, computed.For(sets));
            }

            return _built;
        }
    }

    private IEdmModel Model(Built built, ODataRouteProfile profile)
    {
        if (built.Models.TryGetValue(profile.Prefix, out var model))
        {
            return model;
        }

        // one build per route. A build that throws is not kept: at runtime that is a change Publish refuses, so only the sets of the startup
        // can fail for a reader, which is the app's code to fix
        lock (built)
        {
            if (built.Models.TryGetValue(profile.Prefix, out model))
            {
                return model;
            }

            // the default model first: its build finds the hidden properties a shared base keeps (SharedHidden), which every route denies
            var isDefault = profile == routes.Default;
            var defaultModel = isDefault ? null : Model(built, routes.Default);
            model = Build(built, profile, isDefault);
            model.SetAnnotationValue(model, new DefaultModel(defaultModel ?? model));
            built.Models[profile.Prefix] = model;
            return model;
        }
    }

    private IEdmModel Build(Built built, ODataRouteProfile profile, bool isDefault)
    {
        var logger = services.GetService<ILoggerFactory>()?.CreateLogger<CoworkeeODataModule>();
        if (!options.Value.ModelFromEntityFramework)
        {
            return ODataModel.Build(profile, built.Sets, computed, built.Computed, null, isDefault, logger);
        }

        using var scope = services.CreateScope();
        return ODataModel.Build(profile, built.Sets, computed, built.Computed, type => scope.ServiceProvider.DbContextFor(type).Model.FindEntityType(type), isDefault, logger);
    }

    private sealed record DefaultModel(IEdmModel Model);

    /// <param name="sets">A detached copy of the registry: the one state every model of this version is built from.</param>
    private sealed class Built(ODataEntityRegistry sets, IReadOnlyList<Computed.ODataComputedProperty> computed)
    {
        public long Version { get; } = sets.Version;

        public ODataEntityRegistry Sets { get; } = sets;

        public IReadOnlyList<Computed.ODataComputedProperty> Computed { get; } = computed;

        public ConcurrentDictionary<string, IEdmModel> Models { get; } = new(StringComparer.OrdinalIgnoreCase);
    }
}
