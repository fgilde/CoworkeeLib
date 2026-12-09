using Microsoft.AspNetCore.Builder;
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
    /// the widgets app uses (<c>WidgetCatalog.Register</c>).
    /// </summary>
    public static IServiceCollection AddCoworkeeWidgetsHost(this IServiceCollection services, Action<WidgetRegistry> register)
    {
        var registry = new WidgetRegistry();
        register(registry);
        services.AddSingleton(registry);
        services.AddSingleton(_ => WidgetManifestBuilder.Build(registry));
        return services;
    }

    // MapStaticAssets throws at startup without the host's endpoints manifest (an API without a widgets app, test hosts)
    internal static void MapWidgetsApp(WebApplication app)
    {
        var manifest = Path.Combine(AppContext.BaseDirectory, $"{app.Environment.ApplicationName}.staticwebassets.endpoints.json");
        if (File.Exists(manifest))
        {
            app.MapStaticAssets().RequireCors(WidgetCors.Assets);
        }
    }
}
