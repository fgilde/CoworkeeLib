using Coworkee.Application;
using Elsa.Scheduling;
using Hangfire;
using Hangfire.States;

namespace Coworkee.Workflows.Elsa.Scheduling;

/// <summary>
/// Elsa's timers (Delay, Timer, Cron, StartAt) on the app's Hangfire, in its shared job storage: one job per Elsa task, whichever API instance
/// schedules it. Every instance schedules all timers again when it starts; a task whose job still waits is left alone, under the distributed lock,
/// so several instances and restarts never run a timer twice. Cron tasks are Hangfire recurring jobs (one id per task).
/// </summary>
internal sealed class ElsaScheduler(IBackgroundJobClient jobs, IRecurringJobManager recurring, JobStorage storage, IDistributedLock locks, TimeProvider clock)
    : IWorkflowScheduler
{
    private const string JobField = "job";

    private static readonly HashSet<string> Waiting = [ScheduledState.StateName, EnqueuedState.StateName, ProcessingState.StateName, AwaitingState.StateName];

    public ValueTask ScheduleAtAsync(string taskName, ScheduleNewWorkflowInstanceRequest request, DateTimeOffset at, CancellationToken cancellationToken = default) =>
        OnceAsync(taskName, () => StartLater(taskName, request, null, at), cancellationToken);

    public ValueTask ScheduleAtAsync(string taskName, ScheduleExistingWorkflowInstanceRequest request, DateTimeOffset at, CancellationToken cancellationToken = default) =>
        OnceAsync(taskName, () => ResumeLater(taskName, request.WorkflowInstanceId, request.BookmarkId, null, at), cancellationToken);

    public ValueTask ScheduleRecurringAsync(
        string taskName, ScheduleNewWorkflowInstanceRequest request, DateTimeOffset startAt, TimeSpan interval, CancellationToken cancellationToken = default) =>
        OnceAsync(taskName, () => StartLater(taskName, request, interval, Next(startAt, interval, clock.GetUtcNow())), cancellationToken);

    public ValueTask ScheduleRecurringAsync(
        string taskName, ScheduleExistingWorkflowInstanceRequest request, DateTimeOffset startAt, TimeSpan interval, CancellationToken cancellationToken = default) =>
        OnceAsync(taskName, () => ResumeLater(taskName, request.WorkflowInstanceId, request.BookmarkId, interval, Next(startAt, interval, clock.GetUtcNow())), cancellationToken);

    public ValueTask ScheduleCronAsync(string taskName, ScheduleNewWorkflowInstanceRequest request, string cronExpression, CancellationToken cancellationToken = default)
    {
        var (versionId, definitionId) = Handle(request);
        var (triggerActivityId, correlationId) = (request.TriggerActivityId, request.CorrelationId);
        recurring.AddOrUpdate<ElsaScheduleJob>(RecurringId(taskName),
            job => job.StartAsync(taskName, versionId, definitionId, triggerActivityId, correlationId, null, null, CancellationToken.None), cronExpression);
        return ValueTask.CompletedTask;
    }

    public ValueTask ScheduleCronAsync(string taskName, ScheduleExistingWorkflowInstanceRequest request, string cronExpression, CancellationToken cancellationToken = default)
    {
        var (instanceId, bookmarkId) = (request.WorkflowInstanceId, request.BookmarkId);
        recurring.AddOrUpdate<ElsaScheduleJob>(RecurringId(taskName),
            job => job.ResumeAsync(taskName, instanceId, bookmarkId, null, null, CancellationToken.None), cronExpression);
        return ValueTask.CompletedTask;
    }

    public async ValueTask UnscheduleAsync(string taskName, CancellationToken cancellationToken = default)
    {
        await using var _ = await LockAsync(taskName, cancellationToken);
        recurring.RemoveIfExists(RecurringId(taskName));
        if (JobOf(taskName) is { } jobId)
        {
            jobs.Delete(jobId);
        }

        Forget(taskName);
    }

    /// <summary>The id of a task's one-time job (the waiting one, or the last one while it runs).</summary>
    internal string? JobOf(string taskName)
    {
        using var connection = storage.GetConnection();
        return connection.GetAllEntriesFromHash(Key(taskName))?.GetValueOrDefault(JobField);
    }

    /// <summary>The run of an interval timer due at <paramref name="at"/>, or the first one after now when the instances were down for longer.</summary>
    internal static DateTimeOffset Next(DateTimeOffset at, TimeSpan interval, DateTimeOffset now) =>
        at >= now || interval <= TimeSpan.Zero ? at : at + (interval * Math.Ceiling((now - at) / interval));

    /// <summary>The next run of an interval timer, planned by the job that runs now.</summary>
    internal void Again(string taskName, string jobId) => Remember(taskName, jobId);

    internal void Forget(string taskName)
    {
        using var connection = storage.GetConnection();
        using var transaction = connection.CreateWriteTransaction();
        transaction.RemoveHash(Key(taskName));
        transaction.Commit();
    }

    internal string StartLater(string taskName, string? versionId, string? definitionId, string? triggerActivityId, string? correlationId, TimeSpan? interval, DateTimeOffset at) =>
        jobs.Schedule<ElsaScheduleJob>(job => job.StartAsync(taskName, versionId, definitionId, triggerActivityId, correlationId, interval, at, CancellationToken.None), at);

    internal string ResumeLater(string taskName, string workflowInstanceId, string? bookmarkId, TimeSpan? interval, DateTimeOffset at) =>
        jobs.Schedule<ElsaScheduleJob>(job => job.ResumeAsync(taskName, workflowInstanceId, bookmarkId, interval, at, CancellationToken.None), at);

    private string StartLater(string taskName, ScheduleNewWorkflowInstanceRequest request, TimeSpan? interval, DateTimeOffset at)
    {
        var (versionId, definitionId) = Handle(request);
        return StartLater(taskName, versionId, definitionId, request.TriggerActivityId, request.CorrelationId, interval, at);
    }

    private async ValueTask OnceAsync(string taskName, Func<string> schedule, CancellationToken cancellationToken)
    {
        await using var _ = await LockAsync(taskName, cancellationToken);
        using (var connection = storage.GetConnection())
        {
            if (connection.GetAllEntriesFromHash(Key(taskName))?.GetValueOrDefault(JobField) is { } jobId && connection.GetStateData(jobId)?.Name is { } state && Waiting.Contains(state))
            {
                return;
            }
        }

        Remember(taskName, schedule());
    }

    private void Remember(string taskName, string jobId)
    {
        using var connection = storage.GetConnection();
        using var transaction = connection.CreateWriteTransaction();
        transaction.SetRangeInHash(Key(taskName), [new(JobField, jobId)]);
        transaction.Commit();
    }

    private async Task<IAsyncDisposable> LockAsync(string taskName, CancellationToken cancellationToken) =>
        await locks.AcquireAsync("coworkee-elsa-schedule:" + taskName, TimeSpan.FromSeconds(30), cancellationToken)
        ?? throw new TimeoutException($"The Elsa schedule {taskName} stayed locked for 30 seconds.");

    // ponytail: the handle travels as its two ids; a definition id means its published version, as Elsa's own schedulers start it
    private static (string? VersionId, string? DefinitionId) Handle(ScheduleNewWorkflowInstanceRequest request) =>
        (request.WorkflowDefinitionHandle.DefinitionVersionId, request.WorkflowDefinitionHandle.DefinitionVersionId is null ? request.WorkflowDefinitionHandle.DefinitionId : null);

    private static string Key(string taskName) => "coworkee-elsa-schedule:" + taskName;

    private static string RecurringId(string taskName) => "elsa:" + taskName;
}
