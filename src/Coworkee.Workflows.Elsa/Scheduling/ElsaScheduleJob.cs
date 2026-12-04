using Elsa.Common.Models;
using Elsa.Scheduling;
using Elsa.Workflows.Management;
using Elsa.Workflows.Management.Filters;
using Elsa.Workflows.Runtime;
using Elsa.Workflows.Runtime.Exceptions;
using Elsa.Workflows.Runtime.Messages;
using Hangfire.Server;
using Microsoft.Extensions.Logging;

namespace Coworkee.Workflows.Elsa.Scheduling;

/// <summary>
/// A due Elsa timer: starts the workflow of a trigger (Timer, Cron, StartAt) while its version is still published, or resumes the instance that waits
/// (Delay and the others inside a workflow). A one-time or interval job runs only while its task points to it (see <see cref="ElsaScheduler.MayRunAsync"/>).
/// </summary>
internal sealed partial class ElsaScheduleJob(
    IWorkflowRuntime runtime, IWorkflowDefinitionStore definitions, ElsaScheduler scheduler, TimeProvider clock, ILogger<ElsaScheduleJob> logger)
{
    public async Task StartAsync(string taskName, string request, TimeSpan? interval, DateTimeOffset? at, PerformContext? perform, CancellationToken cancellationToken)
    {
        var start = scheduler.Unpack<ScheduleNewWorkflowInstanceRequest>(request);
        await RunAsync(taskName, interval, at, perform, bookmark: false, next => scheduler.StartLater(taskName, request, interval, next), async () =>
        {
            if (!await PublishedAsync(start.WorkflowDefinitionHandle, cancellationToken))
            {
                LogNotPublished(taskName);
                return;
            }

            var client = await runtime.CreateClientAsync(cancellationToken);
            await client.CreateAndRunInstanceAsync(new CreateAndRunWorkflowInstanceRequest
            {
                WorkflowDefinitionHandle = start.WorkflowDefinitionHandle,
                TriggerActivityId = start.TriggerActivityId,
                CorrelationId = start.CorrelationId,
                Input = start.Input,
                Variables = start.Variables,
                Properties = start.Properties,
                ParentId = start.ParentId,
            }, cancellationToken);
        }, cancellationToken);
    }

    public async Task ResumeAsync(string taskName, string request, TimeSpan? interval, DateTimeOffset? at, PerformContext? perform, CancellationToken cancellationToken)
    {
        var resume = scheduler.Unpack<ScheduleExistingWorkflowInstanceRequest>(request);
        await RunAsync(taskName, interval, at, perform, bookmark: true, next => scheduler.ResumeLater(taskName, request, interval, next), async () =>
        {
            try
            {
                var client = await runtime.CreateClientAsync(resume.WorkflowInstanceId, cancellationToken);
                await client.RunInstanceAsync(new RunWorkflowInstanceRequest
                {
                    BookmarkId = resume.BookmarkId, ActivityHandle = resume.ActivityHandle, Input = resume.Input, Properties = resume.Properties,
                }, cancellationToken);
            }
            catch (WorkflowInstanceNotFoundException exception)
            {
                // deleted or cleaned up meanwhile: nothing waits any more
                LogInstanceGone(exception, resume.WorkflowInstanceId, taskName);
            }
        }, cancellationToken);
    }

    // a cron run (no at) belongs to Hangfire's recurring job; the others run only as the job their task points to and plan an interval's next run after it
    private async Task RunAsync(
        string taskName, TimeSpan? interval, DateTimeOffset? at, PerformContext? perform, bool bookmark, Func<DateTimeOffset, string> again, Func<Task> run,
        CancellationToken cancellationToken)
    {
        if (at is { } due && !await scheduler.MayRunAsync(taskName, perform?.BackgroundJob.Id, due, bookmark, cancellationToken))
        {
            LogStale(taskName, perform?.BackgroundJob.Id);
            return;
        }

        await run();
        if (at is not { } last)
        {
            return;
        }

        if (interval is { } every)
        {
            await scheduler.AgainAsync(taskName, perform!.BackgroundJob.Id, bookmark, () => again(ElsaScheduler.Next(last + every, every, clock.GetUtcNow())), cancellationToken);
        }
        else
        {
            await scheduler.DoneAsync(taskName, perform!.BackgroundJob.Id, bookmark, cancellationToken);
        }
    }

    private async Task<bool> PublishedAsync(global::Elsa.Workflows.Models.WorkflowDefinitionHandle handle, CancellationToken cancellationToken)
    {
        var filter = handle.DefinitionVersionId is { } versionId
            ? new WorkflowDefinitionFilter { Id = versionId }
            : new WorkflowDefinitionFilter { DefinitionId = handle.DefinitionId, VersionOptions = handle.VersionOptions ?? VersionOptions.Published };
        return await definitions.FindAsync(filter, cancellationToken) is { IsPublished: true };
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The Elsa timer {TaskName} is due but its workflow version is no longer published; it does not start")]
    private partial void LogNotPublished(string taskName);

    [LoggerMessage(Level = LogLevel.Information, Message = "The Elsa timer {TaskName} was unscheduled, ran already or moved on to another job than {JobId}; this job does nothing")]
    private partial void LogStale(string taskName, string? jobId);

    [LoggerMessage(Level = LogLevel.Information, Message = "The workflow instance {InstanceId} of the Elsa timer {TaskName} no longer exists")]
    private partial void LogInstanceGone(Exception exception, string instanceId, string taskName);
}
