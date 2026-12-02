using System.Collections.Concurrent;
using Coworkee.Application.Status;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Settings;
using Coworkee.Core.Modularity;
using Microsoft.Extensions.Configuration;
using Coworkee.Infrastructure.Outbox;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NSubstitute;
using RabbitMQ.Client;

namespace Coworkee.EventBus.RabbitMq.Tests;

public sealed record ShipmentArrived(string Number) : IIntegrationEvent;

public sealed record ShipmentLost(string Number) : IIntegrationEvent;

public sealed class Recorder
{
    public ConcurrentQueue<object> Received { get; } = [];
}

internal sealed class ShipmentArrivedHandler(Recorder recorder) : IIntegrationEventHandler<ShipmentArrived>
{
    public Task HandleAsync(ShipmentArrived integrationEvent, CancellationToken cancellationToken)
    {
        recorder.Received.Enqueue(integrationEvent);
        return Task.CompletedTask;
    }
}

internal sealed class ShipmentLostHandler(Recorder recorder) : IIntegrationEventHandler<ShipmentLost>
{
    public Task HandleAsync(ShipmentLost integrationEvent, CancellationToken cancellationToken)
    {
        recorder.Received.Enqueue(integrationEvent);
        throw new InvalidOperationException("broken");
    }
}

public sealed class RabbitMqTests(RabbitMqFixture fixture) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await fixture.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Event_travels_from_the_outbox_through_rabbitmq_to_the_handler()
    {
        var queue = "arrived-" + Guid.NewGuid().ToString("N");
        await using var provider = await StartAsync(queue);

        await PublishAsync(provider, new ShipmentArrived("S1"));

        await WaitUntilAsync(() => !provider.GetRequiredService<Recorder>().Received.IsEmpty);
        provider.GetRequiredService<Recorder>().Received.ShouldHaveSingleItem().ShouldBe(new ShipmentArrived("S1"));
    }

    [Fact]
    public async Task Event_whose_handler_keeps_failing_ends_in_the_dead_letter_queue()
    {
        var queue = "lost-" + Guid.NewGuid().ToString("N");
        await using var provider = await StartAsync(queue);

        await PublishAsync(provider, new ShipmentLost("S2"));

        await using var channel = await provider.GetRequiredService<IConnection>().CreateChannelAsync(cancellationToken: Ct);
        await WaitUntilAsync(async () => await channel.MessageCountAsync(queue + ".dead", Ct) == 1);
        provider.GetRequiredService<Recorder>().Received.Count.ShouldBe(2);
    }

    [Fact]
    public async Task Disabled_transport_delivers_in_process_without_a_consumer()
    {
        await using var provider = fixture.CreateServices("disabled-" + Guid.NewGuid().ToString("N"), enabled: false);

        provider.GetServices<IHostedService>().OfType<RabbitMqConsumer>().ShouldBeEmpty();
        await PublishAsync(provider, new ShipmentArrived("S2"));

        provider.GetRequiredService<Recorder>().Received.ShouldHaveSingleItem().ShouldBe(new ShipmentArrived("S2"));
    }

    [Fact]
    public async Task The_message_bus_card_shows_the_connection_the_queue_and_the_management_link()
    {
        var queue = "status-" + Guid.NewGuid().ToString("N");
        await using var provider = await StartAsync(queue);
        await using (var scope = provider.CreateAsyncScope())
        {
            scope.ServiceProvider.GetServices<ISystemStatusContributor>().OfType<MessageBusStatus>().ShouldHaveSingleItem();
        }

        var tools = new CoworkeeServicesOptions { ["rabbitmq"] = new() { Url = "https://rabbitmq.example.com" } };
        var section = await new MessageBusStatus(provider, provider.GetRequiredService<RabbitMqOptions>(), Options.Create(tools)).GetAsync(Ct);

        (section.Key, section.Title).ShouldBe(("messagebus", "Message bus"));
        var entries = section.Entries.ToDictionary(e => e.Label);
        (entries["RabbitMQ"].Value, entries["RabbitMQ"].Level).ShouldBe(("Connected", SystemStatusLevel.Ok));
        entries["Server version"].Value.ShouldStartWith("4.");
        entries["Queue"].Value.ShouldBe(queue);
        entries["Messages waiting"].Value.ShouldBe("0");
        (entries["Consumers"].Value, entries["Consumers"].Level).ShouldBe(("1", SystemStatusLevel.Ok));
        (entries["Dead letters"].Value, entries["Dead letters"].Level).ShouldBe(("0", SystemStatusLevel.Ok));
        section.Links.ShouldNotBeNull().ShouldHaveSingleItem().ShouldBe(new StatusLink("RabbitMQ management", "https://rabbitmq.example.com", "rabbitmq"));
    }

    [Fact]
    public async Task The_message_bus_card_shows_disconnected_while_the_broker_cannot_be_reached()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [$"{RabbitMqOptions.Section}:ConnectionString"] = $"amqp://guest:guest@127.0.0.1:{FreePort()}",
            [$"{RabbitMqOptions.Section}:Queue"] = "down",
        }).Build();
        var services = new ServiceCollection().AddLogging();
        new CoworkeeRabbitMqEventBusModule().ConfigureServices(new ModuleServiceContext(services, configuration));
        await using var provider = services.BuildServiceProvider();

        var section = await new MessageBusStatus(provider, provider.GetRequiredService<RabbitMqOptions>(), Options.Create(new CoworkeeServicesOptions())).GetAsync(Ct);

        var entry = section.Entries.ShouldHaveSingleItem();
        (entry.Label, entry.Value, entry.Level).ShouldBe(("RabbitMQ", "Disconnected", SystemStatusLevel.Error));
        section.Problems.ShouldNotBeNull().ShouldHaveSingleItem();
        section.Links.ShouldBeNull();
    }

    [Fact]
    public async Task The_message_bus_card_shows_disconnected_when_the_connection_is_closed()
    {
        var connection = Substitute.For<IConnection>();
        connection.IsOpen.Returns(false);

        var section = await Status(connection).GetAsync(Ct);

        var entry = section.Entries.ShouldHaveSingleItem();
        (entry.Label, entry.Value, entry.Level).ShouldBe(("RabbitMQ", "Disconnected", SystemStatusLevel.Error));
        await connection.DidNotReceiveWithAnyArgs().CreateChannelAsync();
    }

    [Fact]
    public async Task A_broker_that_does_not_answer_on_an_open_connection_shows_disconnected_within_the_time_limit()
    {
        // a half-open connection: open until the heartbeat notices, every call waits
        var connection = Substitute.For<IConnection>();
        connection.IsOpen.Returns(true);
        connection.CreateChannelAsync(Arg.Any<CreateChannelOptions?>(), Arg.Any<CancellationToken>()).Returns(async call =>
        {
            await Task.Delay(System.Threading.Timeout.Infinite, call.ArgAt<CancellationToken>(1));
            return (IChannel)null!;
        });
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var section = await Status(connection, TimeSpan.FromMilliseconds(200)).GetAsync(Ct);

        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(5));
        var entry = section.Entries.ShouldHaveSingleItem();
        (entry.Value, entry.Level).ShouldBe(("Disconnected", SystemStatusLevel.Error));
        section.Problems.ShouldNotBeNull().ShouldHaveSingleItem().Message.ShouldContain("did not answer");
    }

    [Fact]
    public async Task The_client_timing_out_shows_disconnected_instead_of_an_unavailable_card()
    {
        var connection = Substitute.For<IConnection>();
        connection.IsOpen.Returns(true);
        connection.CreateChannelAsync(Arg.Any<CreateChannelOptions?>(), Arg.Any<CancellationToken>()).Returns(Task.FromException<IChannel>(new TimeoutException()));

        var section = await Status(connection).GetAsync(Ct);

        section.Entries.ShouldHaveSingleItem().Value.ShouldBe("Disconnected");
    }

    [Fact]
    public async Task Making_the_first_connection_waits_at_most_the_time_limit()
    {
        // the module's factory connects synchronously, up to the client's connect timeout while the broker is down
        using var release = new ManualResetEventSlim();
        await using var provider = new ServiceCollection().AddSingleton<IConnection>(_ =>
        {
            release.Wait(TimeSpan.FromSeconds(30));
            throw new InvalidOperationException("unreachable");
        }).BuildServiceProvider();
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var section = await new MessageBusStatus(provider, new RabbitMqOptions { Queue = "q" }, Options.Create(new CoworkeeServicesOptions())) { Timeout = TimeSpan.FromMilliseconds(200) }.GetAsync(Ct);
        release.Set();

        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(5));
        section.Entries.ShouldHaveSingleItem().Value.ShouldBe("Disconnected");
        section.Problems.ShouldNotBeNull().ShouldHaveSingleItem().Message.ShouldContain("could not be reached");
    }

    private static MessageBusStatus Status(IConnection connection, TimeSpan? timeout = null) =>
        new(new ServiceCollection().AddSingleton(connection).BuildServiceProvider(), new RabbitMqOptions { Queue = "q" }, Options.Create(new CoworkeeServicesOptions()))
        {
            Timeout = timeout ?? TimeSpan.FromSeconds(5),
        };

    private static int FreePort()
    {
        using var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        return ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
    }

    private async Task<ServiceProvider> StartAsync(string queue)
    {
        var provider = fixture.CreateServices(queue);
        foreach (var consumer in provider.GetServices<IHostedService>().OfType<RabbitMqConsumer>())
        {
            await consumer.StartAsync(Ct);
        }

        // events are only routed once the queue is bound
        var connection = provider.GetRequiredService<IConnection>();
        await WaitUntilAsync(async () =>
        {
            await using var channel = await connection.CreateChannelAsync(cancellationToken: Ct);
            try
            {
                return await channel.ConsumerCountAsync(queue, Ct) > 0;
            }
            catch (RabbitMQ.Client.Exceptions.OperationInterruptedException)
            {
                return false;
            }
        });
        return provider;
    }

    private static async Task PublishAsync(IServiceProvider provider, IIntegrationEvent integrationEvent)
    {
        await using (var scope = provider.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IEventBus>().PublishAsync(integrationEvent, Ct);
            await scope.ServiceProvider.GetRequiredService<RabbitDbContext>().SaveChangesAsync(Ct);
        }

        (await provider.GetRequiredService<OutboxProcessor<RabbitDbContext>>().ProcessBatchAsync(10, Ct)).ShouldBe(1);
    }

    private static Task WaitUntilAsync(Func<bool> condition) => WaitUntilAsync(() => Task.FromResult(condition()));

    private static async Task WaitUntilAsync(Func<Task<bool>> condition)
    {
        for (var attempt = 0; attempt < 100 && !await condition(); attempt++)
        {
            await Task.Delay(100, Ct);
        }

        (await condition()).ShouldBeTrue();
    }
}
