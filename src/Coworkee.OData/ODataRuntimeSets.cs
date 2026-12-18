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
            // on a copy: nothing a request reads changes while the change runs, and nothing at all when it throws or a model does not build
            var changed = registry.Detach();
            change(changed);
            if (changed.Version != registry.Version)
            {
                models.Publish(changed);
            }

            // also when the change did nothing: routes of other models than the registry's are what an earlier call left when its refresh threw,
            // or what a change of the app's registry outside this method left (then the models are built here, and a set that does not build throws)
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

        // Each route of the live options gets the new model and container; the entry itself stays, so the dictionary keeps its structure under the
        // requests that read it (Dictionary writes an existing key in place; requests only look a prefix up, nothing enumerates it but MVC's
        // rebuild below).
        // ponytail: the pair is two references, not written atomically, and a request routed just before this line resolves from the new
        // container with the model of its endpoint anyway. The container registers the route's model as a singleton; what serves a request here
        // reads the model from the request (the endpoint's), not from the container, which Requests_never_fail_while_sets_come_go_and_fail pins.
        // Do not enable $batch (or anything else that resolves IEdmModel from the route container) without revisiting this. A snapshot
        // dictionary needs ODataOptions to let its RouteComponents be replaced.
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
