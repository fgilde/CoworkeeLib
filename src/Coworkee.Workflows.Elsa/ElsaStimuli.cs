using Coworkee.Application.Messaging;
using Coworkee.Core.Security;
using Coworkee.Workflows.Elsa.Activities;
using Coworkee.Workflows.Elsa.Signals;
using Elsa.Workflows.Runtime;

namespace Coworkee.Workflows.Elsa;

/// <summary>Hands workflow transitions, decisions, entity changes and the app's signals to Elsa after the commit (outbox), with their data as workflow input.</summary>
internal sealed class ElsaStimuli(IStimulusSender sender, ICurrentUser currentUser)
    : IDomainEventHandler<WorkflowTransitioned>, IDomainEventHandler<ApprovalDecided>, IDomainEventHandler<EntityChanged>, IDomainEventHandler<WorkflowSignal>
{
    public Task HandleAsync(WorkflowTransitioned e, CancellationToken cancellationToken) =>
        SendAsync<WorkflowStateReached>(new StateStimulus(e.EntityType, e.To), new()
        {
            [ElsaInputs.EntityType] = e.EntityType, [ElsaInputs.EntityId] = e.EntityId, [ElsaInputs.From] = e.From, [ElsaInputs.To] = e.To,
            [ElsaInputs.Transition] = e.Transition, [ElsaInputs.Comment] = e.Comment,
        }, cancellationToken);

    public Task HandleAsync(ApprovalDecided e, CancellationToken cancellationToken) =>
        SendAsync<WaitForApproval>(new ApprovalStimulus(e.EntityType, e.EntityId), new()
        {
            [ElsaInputs.EntityType] = e.EntityType, [ElsaInputs.EntityId] = e.EntityId, [ElsaInputs.Status] = e.Status.ToString(), [ElsaInputs.Comment] = e.Comment,
        }, cancellationToken);

    public Task HandleAsync(EntityChanged e, CancellationToken cancellationToken) =>
        SendAsync<EntityChangedTrigger>(new EntityChangeStimulus(e.EntityType, e.Action), new()
        {
            [ElsaInputs.EntityType] = e.EntityType, [ElsaInputs.EntityId] = e.EntityId, [ElsaInputs.Action] = e.Action,
        }, cancellationToken);

    // triggers and workflows waiting for any such signal match the name; those waiting for one entity match the name and its id
    public async Task HandleAsync(WorkflowSignal e, CancellationToken cancellationToken)
    {
        Dictionary<string, object?> Input() => new()
        {
            [ElsaInputs.Signal] = e.Name, [ElsaInputs.EntityType] = e.EntityType, [ElsaInputs.EntityId] = e.EntityId, [ElsaInputs.Payload] = e.Payload,
        };

        await SendAsync<SignalReceived>(new SignalStimulus(e.Name), Input(), cancellationToken);
        if (e.EntityId is { } entityId)
        {
            await SendAsync<SignalReceived>(new SignalStimulus(e.Name, entityId), Input(), cancellationToken);
        }
    }

    private async Task SendAsync<TActivity>(object stimulus, Dictionary<string, object?> input, CancellationToken cancellationToken)
        where TActivity : global::Elsa.Workflows.IActivity
    {
        input[ElsaInputs.UserId] = currentUser.UserId;
        input[ElsaInputs.TenantId] = currentUser.TenantId;
        input[ElsaInputs.ImpersonatorId] = currentUser.ImpersonatorId;
        // the instance keeps who moved it last: a Delay or Timer resumes it without input
        var kept = new[] { ElsaInputs.UserId, ElsaInputs.TenantId, ElsaInputs.ImpersonatorId }
            .Where(key => input[key] is not null).ToDictionary(key => ElsaValues.PropertyPrefix + key, key => (object)input[key]!.ToString()!);
        await sender.SendAsync(global::Elsa.Workflows.Helpers.ActivityTypeNameHelper.GenerateTypeName<TActivity>(), stimulus,
            new StimulusMetadata { Input = input!, Properties = kept }, cancellationToken);
    }
}
