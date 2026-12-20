using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.OData;

/// <summary>Entity sets added, replaced and removed while the app runs.</summary>
public static class ODataRuntime
{
    /// <summary>
    /// Runs <paramref name="change"/> on a copy of the registry (<see cref="ODataEntityRegistry.AddOrReplace"/>, <see cref="ODataEntityRegistry.Remove"/>,
    /// any number of them), builds the model of every OData route from it, and only then shows the changed sets and their models, together and
    /// at once. All or nothing up to here: when the change throws or a model does not build with the new sets, nothing changed, no request saw
    /// anything of it, and the exception comes out.
    /// Then every route gets its model and MVC builds its controllers and endpoints again, once. When the task completes, the next request is
    /// routed by the new sets; requests in flight keep the endpoint, model and entity type they started with. Should that last step throw (a
    /// listener of <see cref="ODataEntityRegistry.ChangeToken"/>), the sets are changed, the exception comes out, and the next call, also one
    /// that changes nothing, builds routes and endpoints again. Nothing makes that next call by itself: until the caller tries again
    /// (<c>ApplyAsync(services, _ =&gt; { })</c> is enough), requests are routed by the endpoints of the sets before.
    /// Calls run one after the other.
    /// </summary>
    public static Task ApplyAsync(IServiceProvider services, Action<ODataEntityRegistry> change) =>
        services.GetRequiredService<ODataRuntimeSets>().ApplyAsync(change);
}
