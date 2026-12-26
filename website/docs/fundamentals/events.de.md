# Events und Sperren

[Domain-Events](messaging.md#domain-events) bleiben innerhalb einer App, Integration-Events gehen über App- und Service-Grenzen hinweg. Beide nutzen dieselbe Outbox. Ein Event wird also erst gesendet, wenn die Änderung gespeichert ist, die es ausgelöst hat.

## Integration-Events

Füge `Coworkee.EventBus` hinzu und lass dein Modul von `CoworkeeEventBusModule` abhängen. Die Events gehören in eine Contracts-Assembly, die Sender und Empfänger referenzieren.

```csharp
public sealed record OrderShipped(Guid OrderId, string Number) : IIntegrationEvent;
```

Veröffentlichen kannst du es aus jedem Handler über `IEventBus`. Das Event landet in der Outbox der aktuellen Unit of Work und wird gesendet, nachdem der Command gespeichert hat:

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

Jede App kann es behandeln. `AddMessagingFromAssembly` findet die Handler wie alle anderen:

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

| Thema | Verhalten |
|---|---|
| Zustellung | Der Outbox-Prozessor (`AddCoworkeeOutboxProcessing<TContext>()`) sendet das Event. Ohne Transport-Paket bekommen es die Handler derselben App direkt. |
| Benutzer | Handler laufen als der Benutzer und Mandant, der das Event veröffentlicht hat. |
| Idempotenz | Jeder Handler läuft in einem eigenen Scope und einer eigenen Transaktion. Seine Änderungen werden zusammen mit einer Zeile in `cw."InboxMessages"` (Message-ID, Handler) gespeichert; wird eine Nachricht erneut zugestellt, laufen Handler, die sie schon verarbeitet haben, nicht noch einmal. `SaveChangesAsync` muss der Handler nicht selbst aufrufen, die Inbox speichert seine Änderungen. |
| Wiederholungen | Schlägt ein Handler fehl, laufen die anderen trotzdem. Im Prozess wiederholt die Outbox die Nachricht bis zu 5-mal mit wachsendem Abstand. Danach bleibt sie mit ihrem Fehler in `cw."OutboxMessages"`. |

## RabbitMQ

Füge `Coworkee.EventBus.RabbitMq` hinzu und lass dein Modul von `CoworkeeRabbitMqEventBusModule` abhängen. Verbunden wird über den Connection-String `rabbitmq` oder `Coworkee:EventBus:RabbitMq:ConnectionString`.

Im Aspire-AppHost startet `options.UseRabbitMq()` den Broker mit seiner Management-Oberfläche. Administratoren des System-Mandanten öffnen sie mit ihrer Coworkee-Anmeldung ([RabbitMQ im AppHost](../hosting/aspire.md#rabbitmq)). `coworkee new --event-bus rabbitMq` schreibt den Aufruf für dich.

Der [Systemstatus](../features/blazor-ui.md#systemstatus) hat eine Karte Nachrichtenbus: Sie zeigt die Verbindung, die Queue der App, deren Consumer, Dead Letters und einen Link zur Management-Oberfläche.

![RabbitMQ-Management nach der Coworkee-Anmeldung](../assets/screenshots/rabbitmq-management-light.webp)

| Einstellung (`Coworkee:EventBus:RabbitMq`) | Standard | Bedeutung |
|---|---|---|
| `Enabled` | true | `false` hält die Events im Prozess (keine Verbindung, kein Consumer), etwa in API-Tests |
| `Exchange` | `coworkee.events` | Direct-Exchange, Routing-Key ist der Event-Typ |
| `Queue` | Name der Entry-Assembly | Queue dieser App: Instanzen einer App teilen sie, jede andere App braucht eine eigene |
| `MaxDeliveries` | 5 | Versuche, bevor eine Nachricht nach `{Queue}.dead` wandert |
| `Prefetch` | 16 | unbestätigte Nachrichten pro Consumer |

Die Outbox markiert eine Nachricht erst als gesendet, wenn der Broker sie bestätigt hat. Jede App bindet ihre Quorum-Queue an die Event-Typen, für die sie Handler hat. Eine fehlgeschlagene Nachricht kommt mit einem Versuchszähler zurück ans Ende der Queue. Erreicht der Zähler `MaxDeliveries`, landet die Nachricht in `{Queue}.dead`, wo du sie dir ansehen kannst. Events, die noch niemand abonniert hat, verwirft der Broker.

## Verteilte Sperren

`IDistributedLock` verhindert, dass dieselbe Arbeit auf mehreren Instanzen doppelt läuft, etwa wenn jemand einen wiederkehrenden Job von Hand startet, während der geplante Lauf noch arbeitet:

```csharp
await using var held = await locks.AcquireAsync("invoice-run", TimeSpan.Zero, cancellationToken);
if (held is null)
{
    return; // eine andere Instanz ist dran
}
```

`AcquireAsync` wartet bis zum Timeout und gibt `null` zurück, wenn die Sperre dann noch belegt ist. Das `DisposeAsync` des Handles gibt sie wieder frei.

| Anbieter | Einrichtung | Hinweise |
|---|---|---|
| Datenbanksperre | Standard mit `AddCoworkeeDbContext` | Postgres Advisory Lock oder SQL Server `sp_getapplock` auf einer eigenen Verbindung. Stürzt der Inhaber ab, wird die Sperre frei, sobald seine Verbindung abbricht. SQLite nutzt eine Dateisperre, das reicht für die Prozesse eines Rechners |
| Redis | `Coworkee:DistributedLock:Provider = Redis` mit `Coworkee.Realtime` und einem Connection-String `redis` | läuft nach 30 s ab, wenn der Inhaber sie nicht mehr verlängert |

Auch die wiederkehrenden Jobs der Bibliothek nutzen die Sperre: die Zusammenfassung der Benachrichtigungen und die Benachrichtigungs-Mails, geplante Exporte und Berichtsabos. Ein manueller Lauf während des geplanten verschickt deshalb keine zweite Mail. Das Exportlimit pro Benutzer und die erste maschinelle Übersetzung der Texte beim Start verwenden sie ebenfalls.
