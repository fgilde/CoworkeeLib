using Coworkee.Workflows.Elsa.Signals;
using Elsa.Extensions;
using Elsa.Workflows;
using Elsa.Workflows.Attributes;
using Elsa.Workflows.Models;

namespace Coworkee.Workflows.Elsa.Activities;

/// <summary>
/// Starts a workflow when the app sends a signal (<see cref="IWorkflowSignals"/>); inside a running workflow it waits for the signal, for one entity
/// when <see cref="EntityId"/> is set (e.g. the booking the workflow started for).
/// </summary>
[Activity("Coworkee", "Coworkee", "Starts or goes on when the app sends a signal, e.g. booking.created.", Kind = ActivityKind.Trigger)]
public sealed class SignalReceived : Trigger
{
    [Input(Description = "The signal's name, e.g. booking.created.")]
    public Input<string> Signal { get; set; } = default!;

    [Input(Description = "Inside a running workflow: wait for the signal of this entity only.")]
    public Input<Guid?> EntityId { get; set; } = default!;

    [Output(Description = "The entity type the signal names.")]
    public Output<string?> SignalEntityType { get; set; } = default!;

    [Output(Description = "The id of the entity the signal names.")]
    public Output<Guid?> SignalEntityId { get; set; } = default!;

    [Output(Description = "What the app sent along, as JSON.")]
    public Output<string?> Payload { get; set; } = default!;

    [Output(Description = "Who sent the signal.")]
    public Output<Guid?> UserId { get; set; } = default!;

    // a trigger matches by name: the entity of a new workflow is whatever the signal names
    protected override object GetTriggerPayload(TriggerIndexingContext context) => new SignalStimulus(context.ExpressionExecutionContext.Get(Signal)!);

    protected override async ValueTask ExecuteAsync(ActivityExecutionContext context)
    {
        if (context.IsTriggerOfWorkflow())
        {
            await FinishAsync(context);
            return;
        }

        var entityId = context.Get(EntityId) is { } id && id != Guid.Empty ? id : (Guid?)null;
        // only signals of the instance's own organisation
        context.CreateBookmark(new SignalStimulus(context.Get(Signal)!, entityId, ElsaValues.Identity(context, ElsaInputs.TenantId)), FinishAsync, includeActivityInstanceId: false);
    }

    private async ValueTask FinishAsync(ActivityExecutionContext context)
    {
        context.Set(SignalEntityType, ElsaValues.Text(context, ElsaInputs.EntityType));
        context.Set(SignalEntityId, ElsaValues.Guid(context, ElsaInputs.EntityId));
        context.Set(Payload, ElsaValues.Text(context, ElsaInputs.Payload));
        context.Set(UserId, ElsaValues.Identity(context, ElsaInputs.UserId));
        await context.CompleteActivityAsync();
    }
}
