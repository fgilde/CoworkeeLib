# Entity changes

On every save, Coworkee goes through the changed entities once. Each added, changed or deleted entity becomes an `EntityChange`. It says what changed (type, id, action, changed values), who changed it (`Actor`), when (`At`) and why (`Reason`), and it holds the request's trace (`CorrelationId`) and the tenant (`TenantId`).

The audit trail, realtime, webhooks and Elsa workflows all use these changes. Your own code can handle them too, either durably through the outbox or in-process.

```csharp
// the shape (Coworkee.Application.Events)
public record EntityChange : IDomainEvent
{
    string EntityType;                       // root CLR type name, as in realtime topics: type:{EntityType}
    string EntityId;                         // the key, parts joined by commas
    ChangeAction Action;                     // Created | Updated | Deleted (also soft) | Restored (soft delete undone)
    IReadOnlyList<PropertyChange> Changes;   // (Property, OldValue, NewValue) as JSON, masked like the audit trail
    ActorInfo? Actor;                        // (UserId, Name, ImpersonatorId); null for the system and anonymous records
    DateTimeOffset At; string? Reason; string? CorrelationId; Guid? TenantId;
}
```

`Changes` follows the [audit rules](../modules/auditing.md#audit-trail): `[Sensitive]` values are `"***"`, `[NotAudited]` types and properties have no values, and owned values arrive as one JSON object.

## Durable handlers

Publish the changes of a type, then handle them. Every change of a published type writes one outbox row in the same save. The handler runs once after the commit, as the user and tenant that saved the change, and is retried when it fails. After a restart it may also run on another instance. Types you do not publish cost nothing.

```csharp
// in the module
services.AddCoworkeeEvents(e => e.PublishChanges<Order>());   // or [PublishChanges] on the entity; derived types count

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

Handlers are found like every other handler (`AddMessagingFromAssembly`). `IEntityChangeHandler<T>` is an `IDomainEventHandler<EntityChange<T>>`, so the same outbox processor, retries and metadata apply.

## In-process subscribers

Through `IEntityEvents`, code in this process hears about every save after its commit. Nothing is stored or retried, and other instances are not told. This suits hosted services, caches, diagnostics and tests:

```csharp
using var subscription = entityEvents.Subscribe<EntityChange<Order>>((change, ct) => cache.EvictAsync(change.EntityId, ct));
entityEvents.Subscribe<EntityChange>((change, ct) => { metrics.Count(change.EntityType, change.Action); return Task.CompletedTask; });
```

If a subscriber fails, the error is logged; the save never fails because of it. Without subscribers, the changes are not kept.

## Why: the change reason

```csharp
using (ChangeReason.Begin("Import from the ERP"))
{
    await importer.RunAsync(ct);   // every change saved inside carries the reason
}

public sealed record CancelOrder(Guid Id, string? Reason) : ICommand<Result>, IHasChangeReason;   // the pipeline opens the scope
```

The reason is stored with every `EntityChange` and audit entry (`cw.AuditEntries.Reason`, at most 500 characters). You find it in `GET /api/v1/audit` (`AuditEntryDto.Reason`), in the record history (`EntityHistoryEntryDto.Reason`) and below the entries of `AuditTimeline` and `CoworkeeEntityHistory`.

## Sinks

The collector runs in the same place as the audit trail always has: after the soft delete, audit field and tenant interceptors, before snapshots and the outbox. The last interceptor of the save hands the changes to every `IEntityChangeSink`. A sink is called inside the save (rows it adds are saved with the change) and again after the commit, or it is told to discard the changes after a failure or rollback.

The library has these sinks:

- the audit trail
- realtime (`EntityChanged` payloads unchanged)
- webhooks (`WebhookEntityChanged` unchanged)
- Elsa (`Watch<T>` writes `Coworkee.Workflows.Elsa.EntityChanged` as before, and a soft delete stays `Updated` there)
- the durable handlers and the in-process subscribers described above

You can add a sink of your own:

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

`ExecuteUpdate` and `ExecuteDelete` skip the change tracker, so they still produce no `EntityChange`.
