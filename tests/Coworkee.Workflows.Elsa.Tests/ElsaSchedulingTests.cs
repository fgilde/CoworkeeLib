using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Workflows;
using Coworkee.Workflows.Elsa.Scheduling;
using Elsa.Common.Models;
using Elsa.Scheduling;
using Elsa.Workflows.Models;
using Hangfire;
using Hangfire.Server;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Workflows.Elsa.Tests;

/// <summary>
/// Elsa's timers run as Hangfire jobs of the app: one job per timer however often it is scheduled, only the job a timer points to runs, a timer that ran
/// is not scheduled again, and the workflow goes on when the job runs.
/// </summary>
public sealed class ElsaSchedulingTests(ElsaApp app) : IAsyncLifetime
{
    private const string Passed = "Two hours passed";

    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ElsaScheduler Scheduler => app.App.Services.GetRequiredService<ElsaScheduler>();

    [Fact]
    public async Task A_delay_waits_as_one_job_until_it_is_due_then_the_workflow_goes_on_once()
    {
        var reviewer = await ReviewerAsync();
        var before = DateTimeOffset.UtcNow;

        await app.SignalAsync(_setup.AdminUserId, _setup.TenantId, "delay.test");

        var (jobId, job) = DelayJob(before);
        job.EnqueueAt.ShouldBeLessThan(DateTime.UtcNow.AddHours(2).AddMinutes(1));
        var taskName = (string)job.Job.Args[0];
        var request = Scheduler.Unpack<ScheduleExistingWorkflowInstanceRequest>((string)job.Job.Args[1]);
        var at = new DateTimeOffset(job.EnqueueAt, TimeSpan.Zero);
        Scheduler.JobOf(taskName).ShouldBe(jobId);
        (await TitlesAsync(reviewer)).ShouldBeEmpty();

        // every instance schedules all timers again when it starts: the waiting job stays the only one
        await Scheduler.ScheduleAtAsync(taskName, request, at, Ct);
        Scheduler.JobOf(taskName).ShouldBe(jobId);
        Jobs().Count(j => (string)j.Value.Job.Args[0] == taskName).ShouldBe(1);

        // a requeue of the job that ran and a restart afterwards run nothing again
        await RunAsync(jobId, job.Job);
        await RunAsync(jobId, job.Job);
        await Scheduler.ScheduleAtAsync(taskName, request, at, Ct);

        (await TitlesAsync(reviewer)).ShouldBe([Passed]);
        (await app.NotificationsAsync()).Single(n => n.UserId == reviewer && n.Title == Passed).Type.ShouldBe("documents.reminder");
        Scheduler.JobOf(taskName).ShouldBeNull();
    }

    [Fact]
    public async Task After_a_delay_the_workflow_still_notifies_when_its_starter_was_deactivated()
    {
        var reviewer = await ReviewerAsync();
        var starter = await new ElsaUsers(app, _setup).CreateAsync($"starter-{Guid.NewGuid():N}@acme.test", "Starters");
        var before = DateTimeOffset.UtcNow;
        await app.SignalAsync(starter, _setup.TenantId, "delay.test");
        var (jobId, job) = DelayJob(before);

        await app.InDbAsync(null, null, db => db.Set<Identity.Domain.User>().IgnoreQueryFilters().Where(u => u.Id == starter)
            .ExecuteUpdateAsync(u => u.SetProperty(x => x.IsActive, false), Ct));
        await RunAsync(jobId, job.Job);

        (await TitlesAsync(reviewer)).ShouldBe([Passed]);
    }

    [Fact]
    public async Task An_interval_timer_has_one_chain_however_often_a_job_is_retried_and_none_after_it_was_unscheduled()
    {
        var taskName = $"interval-{Guid.NewGuid():N}";
        var request = new ScheduleExistingWorkflowInstanceRequest { WorkflowInstanceId = "gone", BookmarkId = "gone" };
        await Scheduler.ScheduleRecurringAsync(taskName, request, DateTimeOffset.UtcNow.AddMinutes(10), TimeSpan.FromMinutes(10), Ct);
        var first = Scheduler.JobOf(taskName)!;

        await RunAsync(first, Job(first));
        var second = Scheduler.JobOf(taskName)!;
        await RunAsync(first, Job(first));
        await RunAsync(first, Job(first));

        second.ShouldNotBe(first);
        Scheduler.JobOf(taskName).ShouldBe(second);
        Jobs().Count(j => (string)j.Value.Job.Args[0] == taskName && j.Key != first).ShouldBe(1);

        await Scheduler.UnscheduleAsync(taskName, Ct);
        await RunAsync(second, Job(second));

        Scheduler.JobOf(taskName).ShouldBeNull();
        Jobs().Count(j => (string)j.Value.Job.Args[0] == taskName && j.Key != first).ShouldBe(0);
    }

    [Fact]
    public async Task A_timer_of_a_version_that_is_no_longer_published_starts_nothing()
    {
        var taskName = $"start-{Guid.NewGuid():N}";
        var request = new ScheduleNewWorkflowInstanceRequest { WorkflowDefinitionHandle = WorkflowDefinitionHandle.ByDefinitionVersionId("not-published") };
        var at = DateTimeOffset.UtcNow.AddHours(1);
        await Scheduler.ScheduleAtAsync(taskName, request, at, Ct);
        var jobId = Scheduler.JobOf(taskName)!;

        await RunAsync(jobId, Job(jobId));
        await Scheduler.ScheduleAtAsync(taskName, request, at, Ct);

        Scheduler.JobOf(taskName).ShouldBeNull();
    }

    [Fact]
    public void The_requests_of_Elsa_reach_the_job_whole()
    {
        var start = new ScheduleNewWorkflowInstanceRequest
        {
            WorkflowDefinitionHandle = WorkflowDefinitionHandle.ByDefinitionId("orders", VersionOptions.Published), CorrelationId = "c-1", ParentId = "p-1",
            TriggerActivityId = "t-1", Input = new Dictionary<string, object> { ["Answer"] = 42 }, Properties = new Dictionary<string, object> { ["Key"] = "value" },
        };
        var resume = new ScheduleExistingWorkflowInstanceRequest
        {
            WorkflowInstanceId = "i-1", BookmarkId = "b-1", ActivityHandle = ActivityHandle.FromActivityId("a-1"), Input = new Dictionary<string, object> { ["Answer"] = 42 },
        };

        var started = Scheduler.Unpack<ScheduleNewWorkflowInstanceRequest>(Scheduler.Pack(start));
        var resumed = Scheduler.Unpack<ScheduleExistingWorkflowInstanceRequest>(Scheduler.Pack(resume));

        (started.WorkflowDefinitionHandle.DefinitionId, started.WorkflowDefinitionHandle.VersionOptions, started.CorrelationId, started.ParentId, started.TriggerActivityId)
            .ShouldBe(("orders", (VersionOptions?)VersionOptions.Published, "c-1", "p-1", "t-1"));
        started.Input!["Answer"].ToString().ShouldBe("42");
        started.Properties!["Key"].ToString().ShouldBe("value");
        (resumed.WorkflowInstanceId, resumed.BookmarkId, resumed.ActivityHandle!.ActivityId, resumed.Input!["Answer"].ToString()).ShouldBe(("i-1", "b-1", "a-1", "42"));
    }

    [Theory]
    [InlineData("10:00", "10:00", "10:00")]
    [InlineData("10:00", "09:55", "10:00")]
    [InlineData("10:00", "10:01", "10:10")]
    [InlineData("10:00", "10:10", "10:10")]
    [InlineData("10:00", "12:34", "12:40")]
    public void An_interval_timer_after_a_pause_runs_next_at_its_first_due_time_after_now(string at, string now, string next)
    {
        static DateTimeOffset Time(string value) => new DateTimeOffset(2026, 12, 4, 0, 0, 0, TimeSpan.Zero).Add(TimeSpan.Parse(value));

        ElsaScheduler.Next(Time(at), TimeSpan.FromMinutes(10), Time(now)).ShouldBe(Time(next));
    }

    private Task<Guid> ReviewerAsync() => new ElsaUsers(app, _setup).CreateAsync($"delay-{Guid.NewGuid():N}@acme.test", "Reviewer", WorkflowPermissions.View);

    private KeyValuePair<string, Hangfire.Storage.Monitoring.ScheduledJobDto> DelayJob(DateTimeOffset before) =>
        Jobs().Single(j => j.Value.EnqueueAt >= before.UtcDateTime.AddHours(2).AddMinutes(-1) && j.Value.EnqueueAt <= before.UtcDateTime.AddHours(3));

    private List<KeyValuePair<string, Hangfire.Storage.Monitoring.ScheduledJobDto>> Jobs() =>
        [.. app.App.Services.GetRequiredService<JobStorage>().GetMonitoringApi().ScheduledJobs(0, 1000)
            .Where(j => j.Value.Job?.Type == typeof(ElsaScheduleJob) && j.Value.Job.Method.Name == nameof(ElsaScheduleJob.ResumeAsync))];

    private Hangfire.Common.Job Job(string jobId)
    {
        using var connection = app.App.Services.GetRequiredService<JobStorage>().GetConnection();
        return connection.GetJobData(jobId)!.Job;
    }

    // what Hangfire does when the job is due (or is retried): the job runs with its own id in the perform context
    private async Task RunAsync(string jobId, Hangfire.Common.Job job)
    {
        var storage = app.App.Services.GetRequiredService<JobStorage>();
        using var connection = storage.GetConnection();
        var perform = new PerformContext(storage, connection, new BackgroundJob(jobId, job, DateTime.UtcNow), new NeverCanceled());
        var parameters = job.Method.GetParameters();
        var args = job.Args.Select((a, i) => parameters[i].ParameterType == typeof(PerformContext) ? perform : a is CancellationToken ? Ct : a).ToArray();
        await using var scope = app.App.Services.CreateAsyncScope();
        await (Task)job.Method.Invoke(scope.ServiceProvider.GetRequiredService(job.Type), args)!;
    }

    private async Task<List<string>> TitlesAsync(Guid userId) => [.. (await app.NotificationsAsync()).Where(n => n.UserId == userId && n.Title == Passed).Select(n => n.Title)];

    private sealed class NeverCanceled : IJobCancellationToken
    {
        public CancellationToken ShutdownToken => CancellationToken.None;

        public void ThrowIfCancellationRequested()
        {
        }
    }
}
