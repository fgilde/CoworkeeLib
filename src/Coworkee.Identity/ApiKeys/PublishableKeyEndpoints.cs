using System.Reflection;
using Coworkee.Contracts.Realtime;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace Coworkee.Identity.ApiKeys;

/// <summary>
/// Where a publishable key works. It sits in public pages, so the library's own endpoints refuse it (chats, files, search, notifications act on its
/// owner's data without a permission), except the web component endpoints, the OData sets (each checks its permission), the realtime hub (it admits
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

        // no endpoint: nothing answers but a 404
        if (context.GetEndpoint() is not { } endpoint)
        {
            return true;
        }

        if (endpoint.Metadata.GetMetadata<Marker>() is not null || endpoint.Metadata.GetMetadata<ControllerActionDescriptor>() is not null)
        {
            return true;
        }

        // the delegate's assembly tells the library's endpoints (assembly metadata Coworkee.Library) from the app's; an endpoint without a delegate
        // (MCP, a bare RequestDelegate) is refused
        return endpoint.Metadata.GetMetadata<MethodInfo>()?.DeclaringType?.Assembly is { } assembly
            && (assembly.GetName().Name == WidgetsServer || !assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Any(a => a.Key == "Coworkee.Library"));
    }

    private sealed class Marker
    {
        public static readonly Marker Instance = new();
    }
}
