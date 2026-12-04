using Elsa.Expressions.Models;
using Elsa.Extensions;
using Elsa.Workflows;
using Elsa.Workflows.Attributes;
using Elsa.Workflows.Models;

namespace Coworkee.Workflows.Elsa.Activities;

/// <summary>Starts (or resumes) a workflow when an entity's Coworkee workflow reaches a state.</summary>
[Activity("Coworkee", "Coworkee", "Starts when an entity's workflow reaches a state, e.g. Products reaching Approved.", Kind = ActivityKind.Trigger)]
public sealed class WorkflowStateReached : Trigger
{
    [Input(Description = "The entity type as declared with AddCoworkeeWorkflows, e.g. Products.")]
    public Input<string> EntityType { get; set; } = default!;

    [Input(Description = "The state, e.g. Approved.")]
    public Input<string> State { get; set; } = default!;

    [Output(Description = "The id of the entity.")]
    public Output<Guid> EntityId { get; set; } = default!;

    [Output(Description = "Who ran the transition; empty when the workflow moved by itself.")]
    public Output<Guid?> UserId { get; set; } = default!;

    protected override object GetTriggerPayload(TriggerIndexingContext context) => Stimulus(context.ExpressionExecutionContext);

    protected override async ValueTask ExecuteAsync(ActivityExecutionContext context)
    {
        if (context.IsTriggerOfWorkflow())
        {
            await FinishAsync(context);
            return;
        }

        // a running instance goes on only for its own tenant; the trigger above starts on any tenant's
        context.CreateBookmark(new TenantStateStimulus(context.Get(EntityType)!, context.Get(State)!, ElsaValues.Identity(context, ElsaInputs.TenantId)), FinishAsync, includeActivityInstanceId: false);
    }

    private async ValueTask FinishAsync(ActivityExecutionContext context)
    {
        context.Set(EntityId, ElsaValues.Guid(context, ElsaInputs.EntityId) ?? Guid.Empty);
        context.Set(UserId, ElsaValues.Identity(context, ElsaInputs.UserId));
        await context.CompleteActivityAsync();
    }

    private StateStimulus Stimulus(ExpressionExecutionContext context) => new(context.Get(EntityType)!, context.Get(State)!);
}
