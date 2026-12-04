using System.Text.Json;
using Coworkee.Core.Security;
using Coworkee.Domain;
using Coworkee.Infrastructure.Outbox;
using Coworkee.Infrastructure.Persistence;

namespace Coworkee.Workflows.Elsa.Signals;

/// <summary>Starts and resumes Elsa workflows from the app's own events (a booking was created, a document uploaded, an alert raised).</summary>
public interface IWorkflowSignals
{
    /// <summary>
    /// Sends the signal <paramref name="name"/> with the save of the current unit of work (in a handler the pipeline saves, elsewhere call
    /// <c>SaveChangesAsync</c>), through the outbox: workflows that start with <c>Signal received</c> of that name start, and running ones that wait for it
    /// go on (those that wait for one entity only for <paramref name="entityId"/>). The workflow gets <paramref name="entityType"/>, <paramref name="entityId"/>
    /// and <paramref name="payload"/> (as JSON) as the outputs of the activity.
    /// </summary>
    Task SendAsync(string name, string? entityType = null, Guid? entityId = null, object? payload = null, CancellationToken cancellationToken = default);
}

/// <summary>A signal for Elsa workflows, written to the outbox with the save that sends it.</summary>
public sealed record WorkflowSignal(string Name, string? EntityType, Guid? EntityId, string? Payload) : IDomainEvent;

/// <summary>What <c>Signal received</c> waits for: a trigger by name only, a waiting workflow by name and, when it names one, the entity id.</summary>
public sealed record SignalStimulus(string Name, Guid? EntityId = null);

internal sealed class WorkflowSignals(CoworkeeDbContext db, ICurrentUser currentUser, TimeProvider clock) : IWorkflowSignals
{
    public const int MaxNameLength = 200;

    public Task SendAsync(string name, string? entityType = null, Guid? entityId = null, object? payload = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(name.Length, MaxNameLength, nameof(name));
        var signal = new WorkflowSignal(name, entityType, entityId, payload is null ? null : JsonSerializer.Serialize(payload, JsonSerializerOptions.Web));
        db.Set<OutboxMessage>().Add(new OutboxMessage
        {
            Type = typeof(WorkflowSignal).AssemblyQualifiedName!,
            Payload = JsonSerializer.Serialize(signal),
            OccurredAt = clock.GetUtcNow(),
            TenantId = currentUser.TenantId,
            ActorId = currentUser.UserId,
            ImpersonatorId = currentUser.ImpersonatorId,
        });
        return Task.CompletedTask;
    }
}
