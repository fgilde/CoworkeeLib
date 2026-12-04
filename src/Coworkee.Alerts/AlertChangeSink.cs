using System.Diagnostics;
using System.Text.Json;
using Coworkee.Application.Messaging;
using Coworkee.Core.Security;
using Coworkee.Domain;
using Coworkee.Infrastructure.Changes;
using Coworkee.Infrastructure.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Coworkee.Alerts;

/// <summary>A watched field of a row of the app's DbContext changed; handled after the commit by <see cref="IAlertSignals"/>.</summary>
public sealed record AlertChangeSignal(string EntitySet, Guid EntityId, string Property, JsonElement? OldValue, JsonElement? NewValue) : IDomainEvent;

/// <summary>
/// Writes an outbox message per change of a field a Changed rule of the tenant watches, in the same save: the change and its signal commit together,
/// the rule is checked after the commit. Saving a rule makes this instance read the watched fields again.
/// </summary>
internal sealed class AlertChangeSink(AlertEntities entities, AlertWatches watches, ICurrentUser currentUser, TimeProvider clock) : IEntityChangeSink
{
    private static readonly HashSet<string> Bookkeeping = new(StringComparer.Ordinal)
    {
        nameof(AlertRule.LastRunAt), nameof(AlertRule.NextRunAt), nameof(AlertRule.LastMatched), nameof(AlertRule.Truncated), nameof(AlertRule.LastError),
        nameof(AlertRule.ModifiedAt), nameof(AlertRule.ModifiedBy),
    };

    private bool _rulesChanged;

    public void Saving(DbContext context, IReadOnlyList<EntityChangeEntry> changes)
    {
        _rulesChanged |= changes.Any(c => c.Entry.Entity is AlertRule && (c.Entry.State != EntityState.Modified
            || c.Entry.Properties.Any(p => p.IsModified && !Bookkeeping.Contains(p.Metadata.Name))));
        var messages = new List<OutboxMessage>();
        foreach (var entry in changes.Select(c => c.Entry).Where(e => e.State == EntityState.Modified && e.Entity is not AlertRule and not AlertOccurrence))
        {
            var type = entry.Metadata.GetRootType().ClrType;
            if (entities.Sets.FirstOrDefault(s => s.EntityType == type) is not { } set || entry.Property("Id").CurrentValue is not Guid id)
            {
                continue;
            }

            var tenant = TenantOf(entry) ?? currentUser.TenantId;
            var watched = watches.Current.Properties(tenant, set.EntitySet);
            foreach (var property in entry.Properties.Where(p => p.IsModified && watched.Contains(p.Metadata.Name) && !Equals(p.OriginalValue, p.CurrentValue)))
            {
                messages.Add(Message(new AlertChangeSignal(set.EntitySet, id, property.Metadata.Name, Json(property.OriginalValue), Json(property.CurrentValue)), tenant));
            }
        }

        context.Set<OutboxMessage>().AddRange(messages);
    }

    public Task CommittedAsync(CancellationToken cancellationToken)
    {
        if (_rulesChanged)
        {
            _rulesChanged = false;
            watches.Changed();
        }

        return Task.CompletedTask;
    }

    public void Discarded() => _rulesChanged = false;

    private OutboxMessage Message(AlertChangeSignal signal, Guid? tenantId) => new()
    {
        Type = typeof(AlertChangeSignal).AssemblyQualifiedName!,
        Payload = JsonSerializer.Serialize(signal),
        OccurredAt = clock.GetUtcNow(),
        TenantId = tenantId,
        ActorId = currentUser.UserId,
        ImpersonatorId = currentUser.ImpersonatorId,
        CorrelationId = Activity.Current?.TraceId.ToHexString(),
    };

    // a value that cannot be written as JSON (geometry, cycles) counts as none
    private static JsonElement? Json(object? value)
    {
        try
        {
            return JsonSerializer.SerializeToElement(value, JsonSerializerOptions.Web);
        }
        catch (Exception exception) when (exception is NotSupportedException or JsonException or InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }

    private static Guid? TenantOf(EntityEntry entry) =>
        entry.Metadata.FindProperty(nameof(IMultiTenant.TenantId)) is { } property ? entry.Property(property.Name).CurrentValue as Guid? : null;
}

/// <summary>Hands the outbox's change signals to the Changed rules, with the tenant and actor of the save.</summary>
internal sealed class AlertChangeSignalHandler(IAlertSignals signals) : IDomainEventHandler<AlertChangeSignal>
{
    public Task HandleAsync(AlertChangeSignal signal, CancellationToken cancellationToken) =>
        signals.ChangedAsync(signal.EntitySet, signal.EntityId, signal.Property, signal.OldValue, signal.NewValue, cancellationToken);
}
