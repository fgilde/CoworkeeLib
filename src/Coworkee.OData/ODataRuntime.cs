using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.OData;

/// <summary>Entity sets added, replaced and removed while the app runs.</summary>
public static class ODataRuntime
{
    /// <summary>
    /// Runs <paramref name="change"/> on the registry (<see cref="ODataEntityRegistry.AddOrReplace"/>, <see cref="ODataEntityRegistry.Remove"/>, any
    /// number of them), then builds the model of every OData route again and has MVC build its controllers and endpoints again, once. When the task
    /// completes, the next request is routed by the new sets; requests in flight keep the endpoint, model and entity type they started with.
    /// Calls run one after the other. All or nothing: when the change throws or a model does not build with the new sets, the registry is as before,
    /// the routes are untouched and the exception comes out.
    /// </summary>
    public static Task ApplyAsync(IServiceProvider services, Action<ODataEntityRegistry> change) =>
        services.GetRequiredService<ODataRuntimeSets>().ApplyAsync(change);
}
