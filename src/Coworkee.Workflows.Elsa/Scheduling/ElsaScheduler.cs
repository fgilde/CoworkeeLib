using System.Globalization;
using Coworkee.Application;
using Elsa.Scheduling;
using Elsa.Workflows;
using Hangfire;
using Hangfire.States;
using Hangfire.Storage;

namespace Coworkee.Workflows.Elsa.Scheduling;

/// <summary>
/// Elsa's timers (Delay, Timer, Cron, StartAt) on the app's Hangfire, in its shared job storage: one job per Elsa task, whichever API instance
/// schedules it. Every instance schedules all timers again when it starts; under the distributed lock a task whose job still waits is left alone and a
/// one-time task that already ran for its time is not run again, so several instances and restarts never run a timer twice. Only the job a task points
/// to may run and plan the next run of an interval timer: a retried, requeued or unscheduled job does nothing. Cron tasks are Hangfire recurring jobs.
/// </summary>
internal sealed class ElsaScheduler(
    IBackgroundJobClient jobs, IRecurringJobManager recurring, JobStorage storage, IDistributedLock locks, IPayloadSerializer serializer, TimeProvider clock)
    : IWorkflowScheduler
{
    private const string JobField = "job";
    private const string RanField = "ran";

    // a bookmark's task is gone soon after it ran; its marker only bridges restarts in between
    private static readonly TimeSpan BookmarkMarker = TimeSpan.FromDays(14);

    private static readonly HashSet<string> Waiting = [ScheduledState.StateName, EnqueuedState.StateName, ProcessingState.StateName, AwaitingState.StateName];

    public ValueTask ScheduleAtAsync(string taskName, ScheduleNewWorkflowInstanceRequest request, DateTimeOffset at, CancellationToken cancellationToken = default) =>
        OnceAsync(taskName, at, () => StartLater(taskName, Pack(request), null, at), bookmark: false, cancellationToken);

    public ValueTask ScheduleAtAsync(string taskName, ScheduleExistingWorkflowInstanceRequest request, DateTimeOffset at, CancellationToken cancellationToken = default) =>
        OnceAsync(taskName, at, () => ResumeLater(taskName, Pack(request), null, at), bookmark: true, cancellationToken);

    public ValueTask ScheduleRecurringAsync(
        string taskName, ScheduleNewWorkflowInstanceRequest request, DateTimeOffset startAt, TimeSpan interval, CancellationToken cancellationToken = default)
    {
        var at = Next(startAt, interval, clock.GetUtcNow());
        return OnceAsync(taskName, at, () => StartLater(taskName, Pack(request), interval, at), bookmark: false, cancellationToken);
    }

    public ValueTask ScheduleRecurringAsync(
        string taskName, ScheduleExistingWorkflowInstanceRequest request, DateTimeOffset startAt, TimeSpan interval, CancellationToken cancellationToken = default)
    {
        var at = Next(startAt, interval, clock.GetUtcNow());
        return OnceAsync(taskName, at, () => ResumeLater(taskName, Pack(request), interval, at), bookmark: true, cancellationToken);
    }

    public ValueTask ScheduleCronAsync(string taskName, ScheduleNewWorkflowInstanceRequest request, string cronExpression, CancellationToken cancellationToken = default)
    {
        var packed = Pack(request);
        recurring.AddOrUpdate<ElsaScheduleJob>(RecurringId(taskName), job => job.StartAsync(taskName, packed, null, null, null, CancellationToken.None), cronExpression);
        return ValueTask.CompletedTask;
    }

    public ValueTask ScheduleCronAsync(string taskName, ScheduleExistingWorkflowInstanceRequest request, string cronExpression, CancellationToken cancellationToken = default)
    {
        var packed = Pack(request);
        recurring.AddOrUpdate<ElsaScheduleJob>(RecurringId(taskName), job => job.ResumeAsync(taskName, packed, null, null, null, CancellationToken.None), cronExpression);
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

        // a marker of a run stays: a timer Elsa schedules again with the same time (a StartAt after a restart) does not run twice
        if (Read(taskName).ContainsKey(RanField))
        {
            Write(taskName, new() { [JobField] = string.Empty }, bookmark: true);
            return;
        }

        using var connection = storage.GetConnection();
        using var transaction = connection.CreateWriteTransaction();
        transaction.RemoveHash(Key(taskName));
        transaction.Commit();
    }

    /// <summary>The id of the job a task points to: the one that waits, or the last one while it runs.</summary>
    internal string? JobOf(string taskName) => Read(taskName).GetValueOrDefault(JobField) is { Length: > 0 } jobId ? jobId : null;

    /// <summary>The run of an interval timer due at <paramref name="at"/>, or the first one after now when the instances were down for longer.</summary>
    internal static DateTimeOffset Next(DateTimeOffset at, TimeSpan interval, DateTimeOffset now) =>
        at >= now || interval <= TimeSpan.Zero ? at : at + (interval * Math.Ceiling((now - at) / interval));

    /// <summary>
    /// Whether the job <paramref name="jobId"/> may run its timer: only the job its task points to (a retry of a job whose successor is planned, a
    /// requeued old job and a job of an unscheduled task do nothing). The task is marked as run for <paramref name="at"/>.
    /// </summary>
    internal async Task<bool> MayRunAsync(string taskName, string? jobId, DateTimeOffset at, bool bookmark, CancellationToken cancellationToken)
    {
        await using var _ = await LockAsync(taskName, cancellationToken);
        if (jobId is null || Read(taskName).GetValueOrDefault(JobField) != jobId)
        {
            return false;
        }

        Write(taskName, new() { [RanField] = at.UtcTicks.ToString(CultureInfo.InvariantCulture) }, bookmark);
        return true;
    }

    /// <summary>Plans the next run of an interval timer after this one ran, unless the task was unscheduled or moved on meanwhile.</summary>
    internal async Task AgainAsync(string taskName, string jobId, bool bookmark, Func<string> schedule, CancellationToken cancellationToken)
    {
        await using var _ = await LockAsync(taskName, cancellationToken);
        if (Read(taskName).GetValueOrDefault(JobField) == jobId)
        {
            Write(taskName, new() { [JobField] = schedule() }, bookmark);
        }
    }

    /// <summary>A one-time timer ran: its job may not run again (a requeue from the dashboard); the marker keeps restarts from scheduling it again.</summary>
    internal async Task DoneAsync(string taskName, string jobId, bool bookmark, CancellationToken cancellationToken)
    {
        await using var _ = await LockAsync(taskName, cancellationToken);
        if (Read(taskName).GetValueOrDefault(JobField) == jobId)
        {
            Write(taskName, new() { [JobField] = string.Empty }, bookmark);
        }
    }

    internal string StartLater(string taskName, string request, TimeSpan? interval, DateTimeOffset at) =>
        jobs.Schedule<ElsaScheduleJob>(job => job.StartAsync(taskName, request, interval, at, null, CancellationToken.None), at);

    internal string ResumeLater(string taskName, string request, TimeSpan? interval, DateTimeOffset at) =>
        jobs.Schedule<ElsaScheduleJob>(job => job.ResumeAsync(taskName, request, interval, at, null, CancellationToken.None), at);

    // the whole request with Elsa's own serializer: input, properties, variables, parent, activity handle and the definition handle with its version
    internal string Pack(object request) => serializer.Serialize(request);

    internal T Unpack<T>(string request) => serializer.Deserialize<T>(request);

    private async ValueTask OnceAsync(string taskName, DateTimeOffset at, Func<string> schedule, bool bookmark, CancellationToken cancellationToken)
    {
        await using var _ = await LockAsync(taskName, cancellationToken);
        var task = Read(taskName);
        if (task.GetValueOrDefault(RanField) is { } ran && long.TryParse(ran, CultureInfo.InvariantCulture, out var ranTicks) && at.UtcTicks <= ranTicks)
        {
            return;
        }

        if (task.GetValueOrDefault(JobField) is { Length: > 0 } jobId)
        {
            using var connection = storage.GetConnection();
            if (connection.GetStateData(jobId)?.Name is { } state && Waiting.Contains(state))
            {
                return;
            }
        }

        Write(taskName, new() { [JobField] = schedule() }, bookmark);
    }

    private Dictionary<string, string> Read(string taskName)
    {
        using var connection = storage.GetConnection();
        return connection.GetAllEntriesFromHash(Key(taskName)) ?? [];
    }

    private void Write(string taskName, Dictionary<string, string> fields, bool bookmark)
    {
        using var connection = storage.GetConnection();
        using var transaction = connection.CreateWriteTransaction();
        transaction.SetRangeInHash(Key(taskName), fields);
        if (bookmark && transaction is JobStorageTransaction expiring)
        {
            expiring.ExpireHash(Key(taskName), BookmarkMarker);
        }

        transaction.Commit();
    }

    private async Task<IAsyncDisposable> LockAsync(string taskName, CancellationToken cancellationToken) =>
        await locks.AcquireAsync("coworkee-elsa-schedule:" + taskName, TimeSpan.FromSeconds(30), cancellationToken)
        ?? throw new TimeoutException($"The Elsa schedule {taskName} stayed locked for 30 seconds.");

    private static string Key(string taskName) => "coworkee-elsa-schedule:" + taskName;

    private static string RecurringId(string taskName) => "elsa:" + taskName;
}
