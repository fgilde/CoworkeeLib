using Coworkee.Account;
using Coworkee.Application.Messaging;
using Coworkee.AspNetCore;
using Coworkee.AspNetCore.RateLimiting;
using Coworkee.Contracts.Widgets;
using Coworkee.Core.Modularity;
using Coworkee.Identity;
using Coworkee.Localization;
using Coworkee.Settings;
using Coworkee.Theming;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Coworkee.Widgets.Server;

/// <summary>
/// Serves the app's widgets to any site: the widgets app and its loader under <see cref="WidgetServerOptions.BasePath"/>, the manifest, a preview
/// frame per widget, and the info and boot calls. The app registers its widgets with <see cref="WidgetHostingExtensions.AddCoworkeeWidgetsHost"/>.
/// </summary>
[DependsOn(typeof(CoworkeeIdentityModule), typeof(CoworkeeSettingsModule), typeof(CoworkeeAccountModule), typeof(CoworkeeLocalizationModule), typeof(CoworkeeThemingModule))]
public sealed class CoworkeeWidgetsServerModule : CoworkeeModule, IWebModule
{
    public override void ConfigureServices(ModuleServiceContext context)
    {
        var services = context.Services;
        services.AddMessagingFromAssembly(typeof(CoworkeeWidgetsServerModule).Assembly);
        services.Configure<WidgetServerOptions>(context.Configuration.GetSection(WidgetServerOptions.Section));
        // a host without AddCoworkeeWidgetsHost starts with no widgets (the endpoints take the manifest); the app's own registration wins
        services.TryAddSingleton(_ => WidgetManifestBuilder.Build(new WidgetRegistry()));
        services.AddCors(cors => cors.AddPolicy(WidgetCors.Assets, policy => policy.AllowAnyOrigin().WithMethods("GET")));
        // the widget origins (setting and publishable keys) count for CORS at once, without a restart
        services.AddSingleton<ISettingDefinitionContributor, WidgetSettingDefinitions>();
        services.AddSingleton<WidgetOrigins>();
        services.AddScoped<IInterceptor, WidgetOriginsCacheInterceptor>();
        services.Replace(ServiceDescriptor.Transient<ICorsPolicyProvider, WidgetCorsPolicyProvider>());
        // the app's own pages count per visitor in the origin budget of the anonymous widget endpoints; Coworkee:Widgets:Anonymous feeds the built-in
        // rules of both policies unless Coworkee:RateLimiting:Policies names them (stored admin rules win over both)
        var configuration = context.Configuration;
        services.AddOptions<CoworkeeRateLimitOptions>().PostConfigure<IOptions<WidgetServerOptions>>((limits, widgets) =>
        {
            limits.OwnOrigins = [.. limits.OwnOrigins.Append(widgets.Value.PublicUrl).Concat(widgets.Value.AppOrigins)
                .Select(WidgetOrigin.Normalize).OfType<string>().Distinct(StringComparer.Ordinal)];
            Feed(CoworkeeRateLimitOptions.Widgets, widgets.Value.Anonymous.PermitLimit);
            Feed(CoworkeeRateLimitOptions.WidgetsOrigin, widgets.Value.Anonymous.OriginPermitLimit);

            void Feed(string policy, int permitLimit)
            {
                if (!configuration.GetSection($"{CoworkeeRateLimitOptions.Section}:Policies:{policy}").Exists() && limits.Policies.TryGetValue(policy, out var rule))
                {
                    rule.PermitLimit = permitLimit;
                }
            }
        });
    }

    public void ConfigureApplication(WebApplication app)
    {
        var options = app.Services.GetRequiredService<IOptions<WidgetServerOptions>>().Value;
        WidgetAssetEndpoints.Map(app, options.BasePath);
        WidgetInfoEndpoints.Map(app);
        WidgetLoginEndpoints.Map(app, options.BasePath);
        WidgetHostingExtensions.MapWidgetsApp(app);
    }
}
