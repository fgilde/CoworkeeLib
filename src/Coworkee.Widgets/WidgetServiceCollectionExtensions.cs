using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Widgets;

public static class WidgetServiceCollectionExtensions
{
    /// <summary>
    /// Widgets inside an app's own runtime (no loader): the registry, its JSON, the texts and the API client. The host adds
    /// <see cref="IWidgetSession"/> and <see cref="WidgetConfig"/>.
    /// </summary>
    public static IServiceCollection AddCoworkeeWidgetComponents(this IServiceCollection services, Action<WidgetRegistry> register)
    {
        AddWidgetCore(services, register);
        return services;
    }

    internal static WidgetRegistry AddWidgetCore(IServiceCollection services, Action<WidgetRegistry> register)
    {
        var registry = new WidgetRegistry();
        register(registry);
        services.AddSingleton(registry);
        services.AddSingleton<WidgetLocalizer>();
        services.AddTransient<WidgetAuthHandler>();
        services.AddHttpClient(CoworkeeWidget.HttpClientName, (sp, client) => client.BaseAddress = ApiBase(sp.GetRequiredService<WidgetConfig>().ApiBase))
            .AddHttpMessageHandler<WidgetAuthHandler>();
        return registry;
    }

    // not an http(s) address: no base, the calls fail one by one (the overlay boots with its defaults) instead of the client throwing for every widget
    private static Uri? ApiBase(string? apiBase) =>
        Uri.TryCreate(apiBase is null || apiBase.EndsWith('/') ? apiBase : apiBase + "/", UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http" ? uri : null;
}
