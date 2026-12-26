# Änderungen an Entities

Bei jedem Speichern geht Coworkee die geänderten Entities einmal durch. Jede angelegte, geänderte oder gelöschte Entity wird zu einer `EntityChange`. Sie sagt, was sich geändert hat (Typ, Id, Aktion, geänderte Werte), wer es war (`Actor`), wann (`At`) und warum (`Reason`), und enthält den Trace der Anfrage (`CorrelationId`) und den Mandanten (`TenantId`).

Audit-Log, Realtime, Webhooks und Elsa-Workflows arbeiten alle mit diesen Änderungen. Auch dein eigener Code kann sie behandeln, entweder dauerhaft über die Outbox oder direkt im Prozess.

```csharp
// die Form (Coworkee.Application.Events)
public record EntityChange : IDomainEvent
{
    string EntityType;                       // Name des CLR-Wurzeltyps, wie in Realtime-Themen: type:{EntityType}
    string EntityId;                         // der Schlüssel, Teile durch Kommas getrennt
    ChangeAction Action;                     // Created | Updated | Deleted (auch weich) | Restored (weiches Löschen zurückgenommen)
    IReadOnlyList<PropertyChange> Changes;   // (Property, OldValue, NewValue) als JSON, maskiert wie im Audit-Protokoll
    ActorInfo? Actor;                        // (UserId, Name, ImpersonatorId); null für das System und anonyme Datensätze
    DateTimeOffset At; string? Reason; string? CorrelationId; Guid? TenantId;
}
```

Für `Changes` gelten die [Audit-Regeln](../modules/auditing.md#audit-protokoll): `[Sensitive]`-Werte sind `"***"`, `[NotAudited]`-Typen und -Felder haben keine Werte, und Owned-Werte kommen als ein JSON-Objekt an.

## Dauerhafte Handler

Zuerst veröffentlichst du die Änderungen eines Typs, dann behandelst du sie. Jede Änderung eines veröffentlichten Typs schreibt im selben Speichervorgang eine Outbox-Zeile. Der Handler läuft einmal nach dem Commit, als der Benutzer und der Mandant, die gespeichert haben, und wird bei Fehlern wiederholt. Nach einem Neustart kann er auch auf einer anderen Instanz laufen. Typen, die du nicht veröffentlichst, kosten nichts.

```csharp
// im Modul
services.AddCoworkeeEvents(e => e.PublishChanges<Order>());   // oder [PublishChanges] an der Entity; abgeleitete Typen zählen mit

public sealed class NotifyWarehouse(INotifier notifier) : IEntityChangeHandler<Order>
{
    public async Task HandleAsync(EntityChange<Order> change, CancellationToken ct)
    {
        if (change.Action == ChangeAction.Updated && change.Changes.Any(c => c.Property == nameof(Order.Status)))
        {
            await notifier.SendAsync(new NotificationRequest(EventTarget.Role("Warehouse"), "Order {0} changed its status")
                { Arguments = [change.EntityId] }, ct);
        }
    }
}
```

Handler werden wie alle anderen gefunden (`AddMessagingFromAssembly`). `IEntityChangeHandler<T>` ist ein `IDomainEventHandler<EntityChange<T>>`, also gelten derselbe Outbox-Prozessor, dieselben Wiederholungen und dieselben Metadaten.

## Abonnenten im Prozess

Über `IEntityEvents` erfährt Code in diesem Prozess von jedem Speichern nach dem Commit. Nichts wird gespeichert oder wiederholt, und andere Instanzen erfahren nichts davon. Das passt für Hosted Services, Caches, Diagnose und Tests:

```csharp
using var subscription = entityEvents.Subscribe<EntityChange<Order>>((change, ct) => cache.EvictAsync(change.EntityId, ct));
entityEvents.Subscribe<EntityChange>((change, ct) => { metrics.Count(change.EntityType, change.Action); return Task.CompletedTask; });
```

Schlägt ein Abonnent fehl, wird der Fehler protokolliert. Das Speichern scheitert daran nie. Ohne Abonnenten werden die Änderungen nicht aufgehoben.

## Warum: der Änderungsgrund

```csharp
using (ChangeReason.Begin("Import from the ERP"))
{
    await importer.RunAsync(ct);   // jede darin gespeicherte Änderung trägt den Grund
}

public sealed record CancelOrder(Guid Id, string? Reason) : ICommand<Result>, IHasChangeReason;   // die Pipeline öffnet den Bereich
```

Der Grund steht an jeder `EntityChange` und jedem Audit-Eintrag (`cw.AuditEntries.Reason`, höchstens 500 Zeichen). Du findest ihn in `GET /api/v1/audit` (`AuditEntryDto.Reason`), im Verlauf eines Datensatzes (`EntityHistoryEntryDto.Reason`) und unter den Einträgen von `AuditTimeline` und `CoworkeeEntityHistory`.

## Sinks

Die Änderungen werden an derselben Stelle gesammelt, an der das Audit-Log schon immer lief: nach den Interceptoren für Soft Delete, Audit-Felder und Mandant, vor Snapshots und Outbox. Der letzte Interceptor des Speicherns gibt sie an jeden `IEntityChangeSink` weiter. Ein Sink wird im Speichervorgang aufgerufen (Zeilen, die er anlegt, werden mit der Änderung gespeichert) und noch einmal nach dem Commit. Nach einem Fehler oder Rollback bekommt er stattdessen Bescheid, dass die Änderungen verworfen sind.

Die Bibliothek hat diese Sinks:

- das Audit-Log
- Realtime (Payloads von `EntityChanged` unverändert)
- Webhooks (`WebhookEntityChanged` unverändert)
- Elsa (`Watch<T>` schreibt `Coworkee.Workflows.Elsa.EntityChanged` wie bisher, ein Soft Delete bleibt dort `Updated`)
- die dauerhaften Handler und die Abonnenten im Prozess von oben

Du kannst einen eigenen Sink ergänzen:

```csharp
internal sealed class SearchIndexSink(SearchQueue queue) : IEntityChangeSink
{
    private readonly List<EntityChange> _pending = [];

    public void Saving(DbContext context, IReadOnlyList<EntityChangeEntry> changes) => _pending.AddRange(changes.Where(c => c.Change.EntityType == "Product").Select(c => c.Change));

    public async Task CommittedAsync(CancellationToken ct) { await queue.EnqueueAsync(_pending, ct); _pending.Clear(); }

    public void Discarded() => _pending.Clear();
}

services.AddScoped<IEntityChangeSink, SearchIndexSink>();
```

`ExecuteUpdate` und `ExecuteDelete` umgehen den Change Tracker und erzeugen deshalb weiterhin keine `EntityChange`.
