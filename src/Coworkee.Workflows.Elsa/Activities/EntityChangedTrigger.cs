using Elsa.Expressions.Models;
using Elsa.Extensions;
using Elsa.Workflows;
using Elsa.Workflows.Attributes;
using Elsa.Workflows.Models;
using Microsoft.Extensions.Logging;

namespace Coworkee.Workflows.Elsa.Activities;

/// <summary>Starts (or resumes) a workflow when an entity of a watched type is created, updated or deleted (AddCoworkeeElsa(e =&gt; e.Watch&lt;T&gt;(...))).</summary>
[Activity("Coworkee", "Coworkee", "Starts when an entity of a watched type is created, updated or deleted.", Kind = ActivityKind.Trigger)]
public sealed partial class EntityChangedTrigger : Trigger
{
    [Input(Description = "The entity type as watched with AddCoworkeeElsa, e.g. Products.")]
    public Input<string> EntityType { get; set; } = default!;

    [Input(Description = "Created, Updated or Deleted.", Options = new[] { "Created", "Updated", "Deleted" }, UIHint = "dropdown")]
    public Input<string> Action { get; set; } = new("Created");

    [Output(Description = "The id of the entity.")]
    public Output<Guid> EntityId { get; set; } = default!;

    [Output(Description = "Who made the change.")]
    public Output<Guid?> UserId { get; set; } = default!;

    protected override object GetTriggerPayload(TriggerIndexingContext context)
    {
        var stimulus = Stimulus(context.ExpressionExecutionContext);

        // a type no Watch<T> names never changes for Elsa: say so when the workflow is published instead of a workflow that silently never starts
        if (!context.ExpressionExecutionContext.GetRequiredService<ElsaWorkflowOptions>().Watched.ContainsValue(stimulus.EntityType ?? string.Empty))
        {
            LogNotWatched(context.ExpressionExecutionContext.GetRequiredService<ILogger<EntityChangedTrigger>>(), stimulus.EntityType, context.WorkflowIndexingContext.Workflow.Identity.DefinitionId);
        }

        return stimulus;
    }

    protected override async ValueTask ExecuteAsync(ActivityExecutionContext context)
    {
        if (context.IsTriggerOfWorkflow())
        {
            await FinishAsync(context);
            return;
        }

        // a running instance goes on only for its own tenant; the trigger above starts on any tenant's
        context.CreateBookmark(new TenantEntityChangeStimulus(context.Get(EntityType)!, context.Get(Action)!, ElsaValues.Identity(context, ElsaInputs.TenantId)), FinishAsync, includeActivityInstanceId: false);
    }

    private async ValueTask FinishAsync(ActivityExecutionContext context)
    {
        context.Set(EntityId, ElsaValues.Guid(context, ElsaInputs.EntityId) ?? Guid.Empty);
        context.Set(UserId, ElsaValues.Identity(context, ElsaInputs.UserId));
        await context.CompleteActivityAsync();
    }

    private EntityChangeStimulus Stimulus(ExpressionExecutionContext context) => new(context.Get(EntityType)!, context.Get(Action)!);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Entity changed in the workflow {DefinitionId} names the entity type '{EntityType}', which no AddCoworkeeElsa(e => e.Watch<T>(...)) watches: it never starts the workflow")]
    private static partial void LogNotWatched(ILogger logger, string? entityType, string definitionId);
}
