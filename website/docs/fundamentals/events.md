# Events and locks

[Domain events](messaging.md#domain-events) stay inside one app, integration events cross app and service boundaries. Both use the same outbox, so an event is only sent once the change that caused it is saved.

## Integration events

Add `Coworkee.EventBus` and depend on `CoworkeeEventBusModule`. Put the events in a contracts assembly that publisher and subscribers reference.

```csharp
public sealed record OrderShipped(Guid OrderId, string Number) : IIntegrationEvent;
```

Publish it from any handler through `IEventBus`. The event goes into the outbox of the current unit of work and is sent after the command has saved:

```csharp
internal sealed class ShipOrderHandler(CoworkeeDbContext db, IEventBus bus) : IHandler<ShipOrder, Result>
{
    public async Task<Result> HandleAsync(ShipOrder command, CancellationToken cancellationToken)
    {
        var order = await db.Set<Order>().SingleAsync(o => o.Id == command.Id, cancellationToken);
        order.Ship();
        await bus.PublishAsync(new OrderShipped(order.Id, order.Number), cancellationToken);
        return Result.Success();
    }
}
```

Any app can handle it. `AddMessagingFromAssembly` finds the handlers like all others:

```csharp
internal sealed class CreateInvoice(CoworkeeDbContext db) : IIntegrationEventHandler<OrderShipped>
{
    public Task HandleAsync(OrderShipped integrationEvent, CancellationToken cancellationToken)
    {
        db.Add(new Invoice { OrderId = integrationEvent.OrderId });
        return Task.CompletedTask;
    }
}
```

| Topic | Behavior |
|---|---|
| Delivery | The outbox processor (`AddCoworkeeOutboxProcessing<TContext>()`) sends the event. Without a transport package the handlers of the same app get it directly. |
| User | Handlers run as the user and tenant that published the event. |
| Idempotency | Each handler runs in its own scope and transaction. Its changes are saved together with a row in `cw."InboxMessages"` (message id, handler); a redelivered message skips handlers that already processed it. The handler does not need to call `SaveChangesAsync`; the inbox saves its changes. |
| Retries | A failing handler does not stop the others. In process, the outbox retries the message with backoff, up to 5 times. After that it stays in `cw."OutboxMessages"` with its error. |

## RabbitMQ

Add `Coworkee.EventBus.RabbitMq` and depend on `CoworkeeRabbitMqEventBusModule`. It connects with the `rabbitmq` connection string or `Coworkee:EventBus:RabbitMq:ConnectionString`.

In the Aspire app host, `options.UseRabbitMq()` starts the broker with its management UI. Administrators of the system tenant open that UI with their Coworkee sign-in ([RabbitMQ in the app host](../hosting/aspire.md#rabbitmq)). `coworkee new --event-bus rabbitMq` writes the call for you.

The [System status](../features/blazor-ui.md#system-status) has a message bus card with the connection, the app's queue, its consumers, dead letters and a link to the management UI.

![RabbitMQ management after the Coworkee sign-in](../assets/screenshots/rabbitmq-management-light.webp)

| Setting (`Coworkee:EventBus:RabbitMq`) | Default | Meaning |
|---|---|---|
| `Enabled` | true | `false` keeps events in process (no connection, no consumer), e.g. in API tests |
| `Exchange` | `coworkee.events` | direct exchange, routing key is the event type |
| `Queue` | entry assembly name | queue of this app: instances of one app share it, every other app needs its own |
| `MaxDeliveries` | 5 | attempts before a message moves to `{Queue}.dead` |
| `Prefetch` | 16 | unacknowledged messages per consumer |

The outbox only marks a message as sent once the broker has confirmed it. Each app binds its quorum queue to the event types it has handlers for. A failing message goes back to the end of the queue with an attempt counter. When the counter reaches `MaxDeliveries`, the message moves to `{Queue}.dead`, where you can inspect it. The broker drops events that nobody has subscribed to yet.

## Distributed locks

`IDistributedLock` keeps the same work from running twice across instances, for example when someone starts a recurring job by hand while the scheduled run is still going:

```csharp
await using var held = await locks.AcquireAsync("invoice-run", TimeSpan.Zero, cancellationToken);
if (held is null)
{
    return; // another instance is on it
}
```

`AcquireAsync` waits up to the timeout and returns `null` if the lock is still taken by then. Disposing the handle releases the lock.

| Provider | Setup | Notes |
|---|---|---|
| Database lock | default with `AddCoworkeeDbContext` | Postgres advisory lock or SQL Server `sp_getapplock` on a connection of its own. If the holder crashes, the lock is released when its connection drops. SQLite uses a file lock, which is enough for the processes of one machine |
| Redis | `Coworkee:DistributedLock:Provider = Redis` with `Coworkee.Realtime` and a `redis` connection string | expires after 30 s unless the holder is alive and extends it |

The library's recurring jobs use the lock too: the notification digest and notification mails, scheduled exports and report subscriptions. A manual run during the scheduled one therefore sends no second mail. The per-user export limit and the first machine translation of texts at startup use it as well.
