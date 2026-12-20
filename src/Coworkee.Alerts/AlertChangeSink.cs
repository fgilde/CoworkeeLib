using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Coworkee.Application.Messaging;
using Coworkee.BackgroundJobs;
using Coworkee.Core.Security;
using Coworkee.Domain;
using Coworkee.Infrastructure.Changes;
using Coworkee.Infrastructure.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.Extensions.Logging;

namespace Coworkee.Alerts;

/// <summary>A watched field of a row of the app's DbContext changed (values as JSON, enums by name); after the commit it queues <see cref="AlertSignalJob"/>.</summary>
public sealed record AlertChangeSignal(string EntitySet, Guid EntityId, string Property, string? OldJson, string? NewJson) : IDomainEvent;

/// <summary>
/// Writes an outbox message per change of a field a Changed rule of the tenant watches, in the same save: the change and its signal commit together,
/// the rule is checked after the commit, in a background job. Saving a rule makes this instance read the watched fields again. Nothing here ever fails the
/// app's save: when the watched fields cannot be read, the change goes without signals (logged).
/// </summary>
internal sealed partial class AlertChangeSink(AlertEntities entities, AlertWatches watches, ICurrentUser currentUser, TimeProvider clock, ILogger<AlertChangeSink> logger)
    : IEntityChangeSink
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerOptions.Web) { Converters = { new JsonStringEnumConverter() } };

    private bool _rulesChanged;

    public void Saving(DbContext context, IReadOnlyList<EntityChangeEntry> changes)
    {
        _rulesChanged |= changes.Any(c => c.Entry.Entity is AlertRule);
        try
        {
            context.Set<OutboxMessage>().AddRange(Signals(changes));
        }
        catch (Exception exception)
        {
            LogNoSignals(exception);
        }
    }

    private List<OutboxMessage> Signals(IReadOnlyList<EntityChangeEntry> changes)
    {
        var messages = new List<OutboxMessage>();
        foreach (var entry in changes.Select(c => c.Entry).Where(e => e.State == EntityState.Modified && e.Entity is not AlertRule and not AlertOccurrence))
        {
            var type = entry.Metadata.GetRootType().ClrType;
            if (entities.SetOf(type) is not { } set || entry.Metadata.FindProperty("Id") is null || entry.Property("Id").CurrentValue is not Guid id)
            {
                continue;
            }

            var tenant = TenantOf(entry) ?? currentUser.TenantId;
            var watched = watches.Current.Properties(tenant, set.EntitySet);
            foreach (var property in entry.Properties.Where(p => p.IsModified && watched.Contains(p.Metadata.Name) && !Equals(p.OriginalValue, p.CurrentValue)))
            {
                messages.Add(Message(new AlertChangeSignal(set.EntitySet, id, property.Metadata.Name, Text(property.OriginalValue), Text(property.CurrentValue)), tenant));
            }
        }

        return messages;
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
    private static string? Text(object? value)
    {
        try
        {
            return value is null ? null : JsonSerializer.Serialize(value, value.GetType(), Json);
        }
        catch (Exception exception) when (exception is NotSupportedException or JsonException or InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The fields alert rules watch could not be read; this save signals no changes")]
    private partial void LogNoSignals(Exception exception);

    private static Guid? TenantOf(EntityEntry entry) =>
        entry.Metadata.FindProperty(nameof(IMultiTenant.TenantId)) is { } property ? entry.Property(property.Name).CurrentValue as Guid? : null;
}

/// <summary>Queues the check of a change signal as a background job (with the tenant and actor of the save): the outbox batch never waits for the rules.</summary>
internal sealed class AlertChangeSignalHandler(IBackgroundJobs jobs) : IDomainEventHandler<AlertChangeSignal>
{
    public Task HandleAsync(AlertChangeSignal signal, CancellationToken cancellationToken)
    {
        jobs.Enqueue<AlertSignalJob, AlertSignalArgs>(new AlertSignalArgs(signal.EntitySet, signal.EntityId, signal.Property, signal.OldJson, signal.NewJson));
        return Task.CompletedTask;
    }
}
