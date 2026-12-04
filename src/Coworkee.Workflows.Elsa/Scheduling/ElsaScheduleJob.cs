using Elsa.Common.Models;
using Elsa.Workflows.Models;
using Elsa.Workflows.Runtime;
using Elsa.Workflows.Runtime.Messages;

namespace Coworkee.Workflows.Elsa.Scheduling;

/// <summary>A due Elsa timer: starts the workflow of a trigger (Timer, Cron, StartAt) or resumes the instance that waits (Delay and the others inside a workflow).</summary>
internal sealed class ElsaScheduleJob(IWorkflowRuntime runtime, ElsaScheduler scheduler, TimeProvider clock)
{
    public async Task StartAsync(
        string taskName, string? definitionVersionId, string? definitionId, string? triggerActivityId, string? correlationId, TimeSpan? interval, DateTimeOffset? at,
        CancellationToken cancellationToken)
    {
        Plan(taskName, interval, at, next => scheduler.StartLater(taskName, definitionVersionId, definitionId, triggerActivityId, correlationId, interval, next));
        var client = await runtime.CreateClientAsync(cancellationToken);
        await client.CreateAndRunInstanceAsync(new CreateAndRunWorkflowInstanceRequest
        {
            WorkflowDefinitionHandle = definitionVersionId is not null
                ? WorkflowDefinitionHandle.ByDefinitionVersionId(definitionVersionId)
                : WorkflowDefinitionHandle.ByDefinitionId(definitionId!, VersionOptions.Published),
            TriggerActivityId = triggerActivityId,
            CorrelationId = correlationId,
        }, cancellationToken);
    }

    public async Task ResumeAsync(string taskName, string workflowInstanceId, string? bookmarkId, TimeSpan? interval, DateTimeOffset? at, CancellationToken cancellationToken)
    {
        Plan(taskName, interval, at, next => scheduler.ResumeLater(taskName, workflowInstanceId, bookmarkId, interval, next));
        var client = await runtime.CreateClientAsync(workflowInstanceId, cancellationToken);
        await client.RunInstanceAsync(new RunWorkflowInstanceRequest { BookmarkId = bookmarkId }, cancellationToken);
    }

    // an interval timer plans its next run before this one runs, a one-time timer is done; a cron run belongs to Hangfire's recurring job (no at)
    private void Plan(string taskName, TimeSpan? interval, DateTimeOffset? at, Func<DateTimeOffset, string> again)
    {
        if (at is null)
        {
            return;
        }

        if (interval is { } every)
        {
            scheduler.Again(taskName, again(ElsaScheduler.Next(at.Value + every, every, clock.GetUtcNow())));
        }
        else
        {
            scheduler.Forget(taskName);
        }
    }
}
