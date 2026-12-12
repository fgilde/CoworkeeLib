using Coworkee.Application.Html;
using Coworkee.Contracts.Widgets;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Widgets.Server;

/// <summary>The CORS policies of the widget endpoints.</summary>
public static class WidgetCors
{
    /// <summary>Any origin may GET: the loader, the manifest and the files of the widgets app.</summary>
    public const string Assets = "coworkee-widget-assets";

    /// <summary>The anonymous widget endpoints; resolved per request from the widget origins.</summary>
    public const string Anonymous = "coworkee-widget-anonymous";
}

public static class WidgetHostingExtensions
{
    /// <summary>
    /// The widgets of the app on the API: the manifest, the preview frame and the info call describe them. Pass the same <paramref name="register"/>
    /// the widgets app uses (<c>WidgetCatalog.Register</c>). HTML pages (CMS) keep the tags of these widgets with their attributes
    /// (<see cref="CustomElementOptions"/>).
    /// </summary>
    public static IServiceCollection AddCoworkeeWidgetsHost(this IServiceCollection services, Action<WidgetRegistry> register)
    {
        var registry = new WidgetRegistry();
        register(registry);
        services.AddSingleton(registry);
        services.AddSingleton(_ => WidgetManifestBuilder.Build(registry));
        services.AddOptions<CustomElementOptions>().Configure<WidgetManifestDto>((options, manifest) =>
        {
            foreach (var widget in manifest.Widgets)
            {
                options.Add(widget.Tag, [.. widget.Parameters.Select(p => p.Attribute), "group", "class"]);
            }
        });
        return services;
    }

    // MapStaticAssets throws at startup without the host's endpoints manifest (an API without a widgets app, test hosts)
    internal static void MapWidgetsApp(WebApplication app, string? manifest = null)
    {
        manifest ??= Path.Combine(AppContext.BaseDirectory, $"{app.Environment.ApplicationName}.staticwebassets.endpoints.json");
        if (File.Exists(manifest))
        {
            app.MapStaticAssets(manifest).RequireCors(WidgetCors.Assets).Add(endpoint => endpoint.RequestDelegate = AnyOrigin(endpoint.RequestDelegate!));
        }
    }

    /// <summary>
    /// <c>Access-Control-Allow-Origin: *</c> on every answer, also without an <c>Origin</c> (CORS adds it only then). The browser keeps the fingerprinted
    /// files for a year and hands its copy to every page of the same site: one loaded without the header (the frame on the API's origin, the external
    /// preview) refused the files to a page of another origin of that site (the developer portal's "as me" frame, a sister domain): the runtime never
    /// started and the widgets kept their skeleton.
    /// </summary>
    internal static RequestDelegate AnyOrigin(RequestDelegate next) => context =>
    {
        context.Response.Headers.AccessControlAllowOrigin = "*";
        return next(context);
    };
}
