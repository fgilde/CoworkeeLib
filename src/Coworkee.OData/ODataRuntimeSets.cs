using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.OData;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

namespace Coworkee.OData;

/// <summary>
/// Entity sets added, replaced and removed while the app runs: the registry changes, every route gets its model built again, and MVC builds its
/// controllers and endpoints again (the feature provider and OData's routing convention read the registry and the routes). When a call returns, the
/// next request is routed by the new sets; requests in flight keep the endpoint, model and entity type they started with.
/// </summary>
internal sealed class ODataRuntimeSets(ODataEntityRegistry registry, IOptionsFactory<ODataOptions> factory, IOptions<ODataOptions> options) : IActionDescriptorChangeProvider
{
    private readonly Lock _gate = new();
    private volatile CancellationTokenSource _changed = new();

    public IChangeToken GetChangeToken() => new CancellationChangeToken(_changed.Token);

    public void AddOrReplace(ODataEntityRegistration registration)
    {
        lock (_gate)
        {
            registry.AddOrReplace(registration);
            Refresh();
        }
    }

    public void Remove(string entitySet)
    {
        lock (_gate)
        {
            if (registry.Remove(entitySet))
            {
                Refresh();
            }
        }
    }

    // OData has no call that replaces a route, and removing one first would leave requests without it. So the options are built once more, as at
    // startup (ODataRoute with the models of the registry's version, the query settings, what the app configures), and each route of the live options
    // gets the new model and container in one assignment; the entry itself stays.
    // ponytail: the container of the model before is not disposed, requests in flight read from it; it goes with the garbage collector
    private void Refresh()
    {
        foreach (var (prefix, components) in factory.Create(Options.DefaultName).RouteComponents)
        {
            options.Value.RouteComponents[prefix] = components;
        }

        var changed = _changed;
        _changed = new CancellationTokenSource();
        changed.Cancel();
    }
}
