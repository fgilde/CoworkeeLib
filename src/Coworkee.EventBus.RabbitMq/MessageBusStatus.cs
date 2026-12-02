using System.Text;
using Coworkee.Application.Status;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace Coworkee.EventBus.RabbitMq;

/// <summary>The message bus card of the System status page: the connection to RabbitMQ, the queue of this app and a link to the management UI.</summary>
internal sealed class MessageBusStatus(IServiceProvider services, RabbitMqOptions options, IOptions<CoworkeeServicesOptions> tools) : ISystemStatusContributor
{
    public async Task<SystemStatusSection> GetAsync(CancellationToken cancellationToken)
    {
        var links = tools.Value.ToolLinks(("rabbitmq", "RabbitMQ management"));
        IConnection connection;
        try
        {
            // the connection is made on first use and throws while the broker cannot be reached
            connection = services.GetRequiredService<IConnection>();
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            return Disconnected(links, exception.Message);
        }

        if (!connection.IsOpen)
        {
            return Disconnected(links, connection.CloseReason?.ReplyText);
        }

        List<SystemStatusEntry> entries =
        [
            SystemStatusEntry.Text("RabbitMQ", "Connected", SystemStatusLevel.Ok),
            new("Server version", connection.ServerProperties is { } server && server.TryGetValue("version", out var value) && value is byte[] version ? Encoding.UTF8.GetString(version) : "-"),
            new("Queue", options.Queue ?? "-"),
        ];
        if (options.Queue is { } queue && await QueueAsync(connection, queue, cancellationToken) is { } own)
        {
            entries.Add(new("Messages waiting", own.MessageCount.ToString()));
            entries.Add(new("Consumers", own.ConsumerCount.ToString(), own.ConsumerCount == 0 ? SystemStatusLevel.Warning : SystemStatusLevel.Ok));
            var dead = await QueueAsync(connection, queue + ".dead", cancellationToken);
            entries.Add(new("Dead letters", (dead?.MessageCount ?? 0).ToString(), dead?.MessageCount > 0 ? SystemStatusLevel.Warning : SystemStatusLevel.Ok));
        }

        return new SystemStatusSection("messagebus", "Message bus", entries, Order: 5, Links: links);
    }

    private static SystemStatusSection Disconnected(IReadOnlyList<StatusLink>? links, string? reason) =>
        new("messagebus", "Message bus", [SystemStatusEntry.Text("RabbitMQ", "Disconnected", SystemStatusLevel.Error)],
            reason is { Length: > 0 } ? [new SystemStatusProblem("RabbitMQ", reason)] : null, Order: 5, Links: links);

    // a passive declare closes its channel when the queue does not exist (an app without handlers has none), hence a channel each
    private static async Task<QueueDeclareOk?> QueueAsync(IConnection connection, string queue, CancellationToken cancellationToken)
    {
        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
        try
        {
            return await channel.QueueDeclarePassiveAsync(queue, cancellationToken);
        }
        catch (RabbitMQ.Client.Exceptions.OperationInterruptedException)
        {
            return null;
        }
    }
}
