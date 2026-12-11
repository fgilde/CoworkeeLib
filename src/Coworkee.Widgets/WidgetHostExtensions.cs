using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using MudBlazor.Services;

namespace Coworkee.Widgets;

/// <summary>The widgets app behind the loader: every widget a custom element, configured by the loader's script tag.</summary>
public static class WidgetHostExtensions
{
    /// <summary>Registers each widget and the overlay (<c>cw-overlay</c>) as custom elements, MudBlazor, the loader's session, languages, realtime and config.</summary>
    public static WebAssemblyHostBuilder AddCoworkeeWidgets(this WebAssemblyHostBuilder builder, Action<WidgetRegistry> register)
    {
        var registry = WidgetServiceCollectionExtensions.AddWidgetCore(builder.Services, register);
        foreach (var widget in registry.All)
            builder.RootComponents.RegisterForJavaScript(widget.Component, widget.Tag, "cwRegister");
        builder.RootComponents.RegisterForJavaScript<CwOverlay>("cw-overlay", "cwRegister");

        builder.Services.AddMudServices();
        // the developer portal's "as me" frame signs in through the app's backend, every other page through the loader
        builder.Services.AddSingleton<IWidgetSession>(sp => sp.GetRequiredService<WidgetConfig>().Bff
            ? new BffWidgetSession(sp.GetRequiredService<IJSRuntime>())
            : new LoaderWidgetSession(sp.GetRequiredService<IJSRuntime>()));
        builder.Services.AddSingleton<LoaderWidgetLanguages>();
        builder.Services.AddSingleton<IWidgetLanguages>(sp => sp.GetRequiredService<LoaderWidgetLanguages>());
        builder.Services.AddSingleton<IWidgetRealtime>(LazyWidgetRealtime.Create);
        builder.Services.AddSingleton(sp => ReadConfig((IJSInProcessRuntime)sp.GetRequiredService<IJSRuntime>()));
        return builder;
    }

    internal static WidgetConfig ReadConfig(IJSInProcessRuntime js) =>
        js.Invoke<JsonElement>("cw._config") is { ValueKind: JsonValueKind.Object } config && config.Deserialize(CoworkeeWidgetsJson.Default.WidgetConfig) is { } read
            ? read
            : throw new InvalidOperationException("cw._config returned no configuration: the widgets app starts only through cw.js.");

    /// <summary>Sets the culture of the loader's config (unknown: English), then runs the host.</summary>
    public static Task RunCoworkeeWidgetsAsync(this WebAssemblyHost host)
    {
        var culture = WidgetCulture.From(host.Services.GetRequiredService<WidgetConfig>().Culture);
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = culture;
        return host.RunAsync();
    }
}
