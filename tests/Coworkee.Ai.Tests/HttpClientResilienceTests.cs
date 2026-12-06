using Coworkee.Core.Modularity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;

namespace Coworkee.Ai.Tests;

public sealed class HttpClientResilienceTests
{
    [Fact]
    public void The_provider_client_runs_without_the_standard_resilience_handler_the_service_defaults_give_every_client()
    {
        var services = new ServiceCollection();
        // what the service defaults of an Aspire app do
        services.ConfigureHttpClientDefaults(http => http.AddStandardResilienceHandler());
        new CoworkeeAiModule().ConfigureServices(new ModuleServiceContext(services, new ConfigurationBuilder().Build()));
        using var provider = services.BuildServiceProvider();
        var handlers = provider.GetRequiredService<IHttpMessageHandlerFactory>();

        Assert.DoesNotContain(Chain(handlers.CreateHandler(AiChat.HttpClientName)), h => h is ResilienceHandler);
        // other clients keep it
        Assert.Contains(Chain(handlers.CreateHandler("other")), h => h is ResilienceHandler);
    }

    private static IEnumerable<HttpMessageHandler> Chain(HttpMessageHandler handler)
    {
        for (HttpMessageHandler? current = handler; current is not null; current = (current as DelegatingHandler)?.InnerHandler)
        {
            yield return current;
        }
    }
}
