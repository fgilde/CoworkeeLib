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

/// <summary>
/// A signal for Elsa workflows, written to the outbox with the save that sends it: one message per kind of receiver, so a retry after a failed send
/// never starts or resumes the others twice.
/// </summary>
public sealed record WorkflowSignal(string Name, string? EntityType, Guid? EntityId, string? Payload, WorkflowSignalTarget Target = WorkflowSignalTarget.Start) : IDomainEvent;

/// <summary>Who one message of a signal reaches.</summary>
public enum WorkflowSignalTarget
{
    /// <summary>Workflows whose trigger is the signal (by name), started in the sender's organisation.</summary>
    Start,

    /// <summary>Instances of the sender's organisation that wait for the signal of any entity.</summary>
    Waiting,

    /// <summary>Instances of the sender's organisation that wait for the signal of its entity.</summary>
    WaitingForEntity,
}

/// <summary>
/// What <c>Signal received</c> waits for: a trigger by name only; a waiting instance by name, its organisation and, when it waits for one, the entity id,
/// so a signal of one organisation never resumes another's instances.
/// </summary>
public sealed record SignalStimulus(string Name, Guid? EntityId = null, Guid? TenantId = null);

internal sealed class WorkflowSignals(CoworkeeDbContext db, ICurrentUser currentUser, TimeProvider clock) : IWorkflowSignals
{
    public const int MaxNameLength = 200;

    public Task SendAsync(string name, string? entityType = null, Guid? entityId = null, object? payload = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(name.Length, MaxNameLength, nameof(name));
        var signal = new WorkflowSignal(name, entityType, entityId, payload is null ? null : JsonSerializer.Serialize(payload, JsonSerializerOptions.Web));
        // an instance without an organisation (started by a timer) waits for (name) like a trigger, which Start reaches
        IEnumerable<WorkflowSignalTarget> targets = [
            WorkflowSignalTarget.Start,
            .. currentUser.TenantId is null ? [] : new[] { WorkflowSignalTarget.Waiting },
            .. entityId is null ? [] : new[] { WorkflowSignalTarget.WaitingForEntity },
        ];
        db.Set<OutboxMessage>().AddRange(targets.Select(target => new OutboxMessage
        {
            Type = typeof(WorkflowSignal).AssemblyQualifiedName!,
            Payload = JsonSerializer.Serialize(signal with { Target = target }),
            OccurredAt = clock.GetUtcNow(),
            TenantId = currentUser.TenantId,
            ActorId = currentUser.UserId,
            ImpersonatorId = currentUser.ImpersonatorId,
        }));
        return Task.CompletedTask;
    }
}
