using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.OData;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

namespace Coworkee.OData;

/// <summary>
/// The one place that changes the sets while the app runs (<see cref="ODataRuntime.ApplyAsync"/>): the change is made on a copy of the registry,
/// every route's model is built from it, then sets and models are shown together, every route gets its new model, and MVC builds its controllers
/// and endpoints again (the feature provider and OData's routing convention read the registry and the routes; MVC listens to <see cref="GetChangeToken"/>).
/// </summary>
internal sealed class ODataRuntimeSets(ODataEntityRegistry registry, ODataModels models, ODataRoutes routes, IOptionsFactory<ODataOptions> factory, IOptions<ODataOptions> options)
    : IActionDescriptorChangeProvider
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    // the routes have their models, MVC was not told yet (or a listener threw): the next call tells it again. Read and written under the gate.
    private bool _unsignalled;

    public IChangeToken GetChangeToken() => registry.ChangeToken();

    public async Task ApplyAsync(Action<ODataEntityRegistry> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        await _gate.WaitAsync();
        try
        {
            // on a copy: nothing a request reads changes while the change runs, and nothing at all when it throws or a model does not build.
            // The registry itself takes no change but this one from here on (also when no model was asked for yet).
            registry.Serve();
            var changed = registry.Detach();
            change(changed);
            if (changed.Version != registry.Version)
            {
                models.Publish(changed);
            }

            // also when the change did nothing: routes of other models than the registry's are what an earlier call left when its refresh threw
            if (_unsignalled || !ReferenceEquals(options.Value.RouteComponents[routes.Default.Prefix].EdmModel, models.Of(routes.Default)))
            {
                Refresh();
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private void Refresh()
    {
        // OData has no call that replaces a route, and removing one first would leave requests without it. So the options are built once more, as at
        // startup (ODataRoute with the models of the registry's version, the query settings, what the app configures).
        var built = factory.Create(Options.DefaultName).RouteComponents;

        // Each route of the live options gets the new model and container in place, under the requests that read the dictionary.
        // ponytail: verified against the decompiled Microsoft.AspNetCore.OData 9.5.0 and .NET 10.0.16, and to be checked again on every bump
        // of the OData package: Dictionary overwrites an existing key without a version bump or a resize, so concurrent lookups stay valid;
        // a request takes only the container from the pair (ODataOptions.GetRouteServices) and its model from the endpoint's metadata
        // (ODataRoutingMatcherPolicy); only $batch reads IEdmModel from the container. So the pair being two references that are not written
        // atomically does no harm: a request routed just before this line resolves from the new container with the model of its endpoint
        // (Requests_never_fail_while_sets_come_go_and_fail pins it). Do not enable $batch, or anything else that resolves IEdmModel from the
        // route container, without revisiting this. A snapshot dictionary needs ODataOptions to let its RouteComponents be replaced.
        // ponytail: the container of the model before is not disposed. Requests in flight resolve from it, ODataRoute adds no disposable service
        // to it, and it goes with the garbage collector once they are done.
        _unsignalled = true;
        foreach (var (prefix, components) in built)
        {
            options.Value.RouteComponents[prefix] = components;
        }

        // MVC builds controllers and endpoints inside this call; when a listener throws, the next ApplyAsync signals again
        registry.Signal();
        _unsignalled = false;
    }
}
