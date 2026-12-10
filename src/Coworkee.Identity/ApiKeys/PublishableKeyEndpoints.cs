using System.Reflection;
using Coworkee.AspNetCore.Http;
using Coworkee.Contracts.Realtime;
using Coworkee.OData;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace Coworkee.Identity.ApiKeys;

/// <summary>
/// Where a publishable key works. It sits in public pages, so the library's own endpoints refuse it (chats, files, search, notifications act on its
/// owner's data without a permission), except the web component endpoints, the library's OData sets (each checks its permission), the realtime hub (it admits
/// only entity topics for such a key) and endpoints marked with <see cref="AllowPublishableKeys{TBuilder}"/>. The app's endpoints pass: they
/// dispatch requests, and the dispatcher sends a publishable key's request only when it checks a permission or carries <c>[NoPermissionRequired]</c>.
/// </summary>
internal static class PublishableKeyEndpoints
{
    private const string WidgetsServer = "Coworkee.Widgets.Server";

    /// <summary>Lets publishable keys reach a library endpoint (one that checks permissions or answers only about the key itself).</summary>
    public static TBuilder AllowPublishableKeys<TBuilder>(this TBuilder builder) where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(Marker.Instance);

    internal static bool Reaches(HttpContext context)
    {
        if (context.Request.Path.StartsWithSegments(RealtimeHubMethods.Path, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // no endpoint: app middleware (app.Map, app.Use) may answer itself, as the key's owner with no check at all; such a key gets nothing there
        if (context.GetEndpoint() is not { } endpoint)
        {
            return false;
        }

        if (endpoint.Metadata.GetMetadata<Marker>() is not null)
        {
            return true;
        }

        // MVC: the library's OData sets check their permission per set; any other controller counts by its assembly
        if (endpoint.Metadata.GetMetadata<ControllerActionDescriptor>() is { } action)
        {
            return IsODataSet(action.ControllerTypeInfo) || IsApps(action.ControllerTypeInfo.Assembly);
        }

        // a request mapped from its [Get]/[Post]/... counts by the request's assembly, as the library's code maps it; any other endpoint by its
        // delegate's assembly. An endpoint without either (MCP, a bare RequestDelegate) is refused
        return (endpoint.Metadata.GetMetadata<RequestEndpointMetadata>()?.RequestType.Assembly ?? endpoint.Metadata.GetMetadata<MethodInfo>()?.DeclaringType?.Assembly)
            is { } assembly && IsApps(assembly);
    }

    // the assembly metadata Coworkee.Library tells the library's assemblies from the app's; the web component endpoints are meant for these keys
    private static bool IsApps(Assembly assembly) =>
        assembly.GetName().Name == WidgetsServer || !assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Any(a => a.Key == "Coworkee.Library");

    private static bool IsODataSet(Type? controller)
    {
        for (; controller is not null; controller = controller.BaseType)
        {
            if (controller.IsGenericType && controller.GetGenericTypeDefinition() == typeof(EntityODataController<>))
            {
                return true;
            }
        }

        return false;
    }

    private sealed class Marker
    {
        public static readonly Marker Instance = new();
    }
}
