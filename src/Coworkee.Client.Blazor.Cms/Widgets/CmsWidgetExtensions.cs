using System.Globalization;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Widgets;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Client.Blazor.Cms.Widgets;

public static class CmsWidgetExtensions
{
    /// <summary>The name of the widgets' API client (<c>CoworkeeWidget.Api</c>).</summary>
    internal const string HttpClientName = "coworkee-widgets";

    /// <summary>
    /// Web components on the HTML pages of the CMS, rendered as their own components in the app (no loader, no frame): the widgets of
    /// <paramref name="register"/> (the same <c>WidgetCatalog.Register</c> the widgets app and the API use), the app's sign-in and realtime for them,
    /// the app's language, its languages (<c>cw-language-switch</c> switches the app) and texts, and their API client at <paramref name="baseAddress"/> with the handlers of the app's own clients. Call it after
    /// <c>AddCoworkeeCms</c>.
    /// </summary>
    public static IServiceCollection AddCoworkeeCmsWidgets(this IServiceCollection services, Uri baseAddress, Action<WidgetRegistry> register)
    {
        services.AddCoworkeeWidgetComponents(register);
        services.AddScoped<IWidgetSession, AppWidgetSession>();
        services.AddScoped<IWidgetRealtime, AppWidgetRealtime>();
        services.AddScoped<IWidgetLanguages, AppWidgetLanguages>();
        // read per widget: the app's language may change while it runs
        services.AddTransient(_ => new WidgetConfig(baseAddress.ToString(), null, CultureInfo.CurrentUICulture.Name, "app"));
        services.AddSingleton(sp =>
        {
            var texts = new WidgetLocalizer();
            var localizer = sp.GetRequiredService<CoworkeeLocalizer>();
            texts.Use(localizer.Find);
            return texts;
        });
        // the culture and problem text handlers come with every client (AddCoworkeeClient); the backend takes writes with its CSRF header only
        services.AddTransient<CsrfHeaderHandler>();
        services.AddHttpClient(HttpClientName).AddHttpMessageHandler<CsrfHeaderHandler>();
        return services;
    }

    /// <summary>The header the app's backend wants on every write it forwards with the session cookie, as the library's API clients send it.</summary>
    internal sealed class CsrfHeaderHandler : DelegatingHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            request.Headers.TryAddWithoutValidation("X-CSRF", "1");
            return base.SendAsync(request, cancellationToken);
        }
    }
}
