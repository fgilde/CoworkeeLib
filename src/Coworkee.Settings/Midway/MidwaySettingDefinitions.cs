using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Coworkee.Settings.Midway;

/// <summary>The setting <see cref="MidwaySettings.RouteOutgoingRequests"/>, offered only while the app host wired Midway; its default comes from <see cref="CoworkeeMidwayOptions.RouteOutgoingRequests"/>.</summary>
internal sealed class MidwaySettingDefinitions(IOptions<CoworkeeMidwayOptions> options) : ISettingDefinitionContributor
{
    public void Define(SettingDefinitionContext context)
    {
        if (!options.Value.IsWired)
        {
            return;
        }

        context.Group(MidwaySettings.Group, "Midway")
            .Add(MidwaySettings.RouteOutgoingRequests, "Route outgoing requests through Midway", SettingType.Bool, [SettingScope.Global],
                options.Value.RouteOutgoingRequests ? "true" : "false",
                description: "Webhook deliveries and calls to external APIs go through Midway, which records them with headers and bodies (tokens and personal data included) and decrypts HTTPS. Switch it on to debug and off again afterwards.");
    }
}

/// <summary>Follows the setting every few seconds on every instance (a save clears the settings cache at once here, through Redis on the others).</summary>
internal sealed partial class MidwayRoutingService(MidwayRouting routing, IServiceScopeFactory scopes, IOptions<CoworkeeMidwayOptions> options, ILogger<MidwayRoutingService> logger)
    : BackgroundService
{
    internal static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!routing.IsWired)
        {
            if (options.Value.RouteOutgoingRequests)
            {
                LogNotWired(logger);
            }

            return;
        }

        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await routing.RefreshAsync(scope.ServiceProvider.GetRequiredService<ISettingProvider>(), stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // e.g. before the migrations created the settings table; the next round tries again
                LogUnreadable(logger, exception);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Coworkee:Midway:RouteOutgoingRequests is on, but the app host wired no Midway (Coworkee:Midway:Url and ProxyUrl are empty): outgoing requests go out directly.")]
    private static partial void LogNotWired(ILogger logger);

    [LoggerMessage(Level = LogLevel.Debug, Message = "The setting Midway.RouteOutgoingRequests could not be read; trying again shortly.")]
    private static partial void LogUnreadable(ILogger logger, Exception exception);
}

internal static class MidwayServiceCollectionExtensions
{
    /// <summary>Midway's routing for every service with the settings module; inactive without <c>Coworkee:Midway</c>.</summary>
    public static void AddMidwayRouting(this IServiceCollection services)
    {
        services.AddOptions<CoworkeeMidwayOptions>().BindConfiguration(CoworkeeMidwayOptions.Section);
        services.TryAddSingleton<MidwayRouting>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IHttpMessageHandlerBuilderFilter, MidwayHandlerFilter>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<ISettingDefinitionContributor, MidwaySettingDefinitions>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, MidwayRoutingService>());
    }
}
