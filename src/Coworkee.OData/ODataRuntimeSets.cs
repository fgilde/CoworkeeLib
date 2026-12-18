using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.OData;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

namespace Coworkee.OData;

/// <summary>
/// The one place that changes the sets while the app runs (<see cref="ODataRuntime.ApplyAsync"/>): the registry changes, every route gets its model
/// built again, and MVC builds its controllers and endpoints again (the feature provider and OData's routing convention read the registry and the
/// routes; MVC listens to <see cref="GetChangeToken"/>).
/// </summary>
internal sealed class ODataRuntimeSets(ODataEntityRegistry registry, IOptionsFactory<ODataOptions> factory, IOptions<ODataOptions> options) : IActionDescriptorChangeProvider
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    public IChangeToken GetChangeToken() => registry.ChangeToken();

    public async Task ApplyAsync(Action<ODataEntityRegistry> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        await _gate.WaitAsync();
        try
        {
            var before = registry.Snapshot();
            var version = registry.Version;
            IDictionary<string, (Microsoft.OData.Edm.IEdmModel EdmModel, IServiceProvider ServiceProvider)> routes;
            try
            {
                change(registry);
                if (registry.Version == version)
                {
                    return;
                }

                // OData has no call that replaces a route, and removing one first would leave requests without it. So the options are built once more, as
                // at startup (ODataRoute with the models of the registry's version, the query settings, what the app configures): a model that does
                // not build with the new sets fails here, before anything a request reads has changed.
                routes = factory.Create(Options.DefaultName).RouteComponents;
            }
            catch
            {
                registry.Restore(before);
                throw;
            }

            // Each route of the live options gets the new model and container; the entry itself stays, so the dictionary keeps its structure under the
            // requests that read it (Dictionary writes an existing key in place; requests only look a prefix up, nothing enumerates it but MVC's
            // rebuild below).
            // ponytail: the pair is two references, not written atomically. A request reads only the container from it (OData 9.5: its model comes
            // from its endpoint), and a request routed just before this line pairs the model before with the new container anyway: the containers hold
            // nothing of a model (ODataRoute), which Requests_never_fail_while_the_set_is_replaced pins. A snapshot dictionary needs ODataOptions
            // to let its RouteComponents be replaced.
            // ponytail: the container of the model before is not disposed. Requests in flight resolve from it, it holds no disposable service
            // (ODataRoute, OData's defaults), and it goes with the garbage collector once they are done.
            foreach (var (prefix, components) in routes)
            {
                options.Value.RouteComponents[prefix] = components;
            }

            // MVC builds controllers and endpoints inside this call
            registry.Signal();
        }
        finally
        {
            _gate.Release();
        }
    }
}
