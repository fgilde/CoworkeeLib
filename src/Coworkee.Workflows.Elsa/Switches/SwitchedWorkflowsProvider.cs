using Elsa.Mediator.Contracts;
using Elsa.Workflows.Activities;
using Elsa.Workflows.Management;
using Elsa.Workflows.Management.Entities;
using Elsa.Workflows.Management.Notifications;
using Elsa.Workflows.Models;
using Elsa.Workflows.Runtime;

namespace Coworkee.Workflows.Elsa.Switches;

/// <summary>
/// Hands the workflows of a provider (C# workflows of <c>AddWorkflow&lt;T&gt;()</c>, files) to Elsa unpublished while they are switched off: Elsa stores
/// them at every start and would publish them again, with their triggers. Whatever the provider, a switched-off definition stays off after a restart.
/// </summary>
internal sealed class SwitchedWorkflowsProvider(IWorkflowsProvider inner, ElsaWorkflowSwitches switches) : IWorkflowsProvider
{
    public string Name => inner.Name;

    public async ValueTask<IEnumerable<MaterializedWorkflow>> GetWorkflowsAsync(CancellationToken cancellationToken = default)
    {
        var workflows = (await inner.GetWorkflowsAsync(cancellationToken)).ToList();
        var off = await switches.DisabledAsync(cancellationToken);
        foreach (var workflow in workflows.Select(w => w.Workflow).Where(w => off.Contains(w.Identity.DefinitionId)))
        {
            workflow.Publication = workflow.Publication with { IsPublished = false };
        }

        return workflows;
    }
}

/// <summary>
/// A C# workflow comes out of the materializer as it was built, always published: retracting it in Studio or on the workflows page indexed its triggers
/// again and it kept starting. It now carries the publication of its stored definition, like the designer's workflows.
/// </summary>
internal sealed class StoredPublicationMaterializer(IWorkflowMaterializer inner) : IWorkflowMaterializer
{
    public string Name => inner.Name;

    public async ValueTask<Workflow> MaterializeAsync(WorkflowDefinition definition, CancellationToken cancellationToken = default)
    {
        var workflow = await inner.MaterializeAsync(definition, cancellationToken);
        workflow.Publication = new WorkflowPublication(definition.IsLatest, definition.IsPublished);
        return workflow;
    }
}

/// <summary>Publishing a definition (Studio, the workflows page) switches it on, retracting it switches it off and remembers the version that ran.</summary>
internal sealed class WorkflowSwitchRecorder(ElsaWorkflowSwitches switches)
    : INotificationHandler<WorkflowDefinitionPublished>, INotificationHandler<WorkflowDefinitionRetracted>
{
    public Task HandleAsync(WorkflowDefinitionPublished notification, CancellationToken cancellationToken) =>
        switches.RecordAsync(notification.WorkflowDefinition.DefinitionId, true, null, cancellationToken);

    public Task HandleAsync(WorkflowDefinitionRetracted notification, CancellationToken cancellationToken) =>
        switches.RecordAsync(notification.WorkflowDefinition.DefinitionId, false, notification.WorkflowDefinition.Version, cancellationToken);
}
