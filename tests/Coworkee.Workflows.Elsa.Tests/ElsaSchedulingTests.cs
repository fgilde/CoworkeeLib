using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Workflows;
using Coworkee.Workflows.Elsa.Scheduling;
using Elsa.Scheduling;
using Hangfire;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Workflows.Elsa.Tests;

/// <summary>Elsa's timers run as Hangfire jobs of the app: one job per timer however often it is scheduled, the workflow goes on when the job runs.</summary>
public sealed class ElsaSchedulingTests(ElsaApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task A_delay_waits_as_one_job_until_it_is_due_then_the_workflow_goes_on()
    {
        var reviewer = await new ElsaUsers(app, _setup).CreateAsync($"delay-{Guid.NewGuid():N}@acme.test", "Reviewer", WorkflowPermissions.View);
        var before = DateTimeOffset.UtcNow;

        await app.SignalAsync(_setup.AdminUserId, _setup.TenantId, "delay.test");

        var (jobId, job) = DelayJobs().Single(j => j.Value.EnqueueAt >= before.UtcDateTime.AddHours(2).AddMinutes(-1));
        job.EnqueueAt.ShouldBeLessThan(DateTime.UtcNow.AddHours(2).AddMinutes(1));
        var taskName = (string)job.Job.Args[0];
        var scheduler = app.App.Services.GetRequiredService<ElsaScheduler>();
        scheduler.JobOf(taskName).ShouldBe(jobId);
        (await TitlesAsync(reviewer)).ShouldBeEmpty();

        // every instance schedules all timers again when it starts: the waiting job stays the only one
        await scheduler.ScheduleAtAsync(taskName, new ScheduleExistingWorkflowInstanceRequest { WorkflowInstanceId = (string)job.Job.Args[1], BookmarkId = (string?)job.Job.Args[2] },
            new DateTimeOffset(job.EnqueueAt, TimeSpan.Zero), TestContext.Current.CancellationToken);
        scheduler.JobOf(taskName).ShouldBe(jobId);
        DelayJobs().Count(j => (string)j.Value.Job.Args[0] == taskName).ShouldBe(1);

        await RunAsync(job.Job);

        (await TitlesAsync(reviewer)).ShouldBe(["Two hours passed"]);
        (await app.NotificationsAsync()).Single(n => n.UserId == reviewer && n.Title == "Two hours passed").Type.ShouldBe("documents.reminder");
        scheduler.JobOf(taskName).ShouldBeNull();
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

    private List<KeyValuePair<string, Hangfire.Storage.Monitoring.ScheduledJobDto>> DelayJobs() =>
        [.. app.App.Services.GetRequiredService<JobStorage>().GetMonitoringApi().ScheduledJobs(0, 500)
            .Where(j => j.Value.Job?.Type == typeof(ElsaScheduleJob) && j.Value.Job.Method.Name == nameof(ElsaScheduleJob.ResumeAsync))];

    // what Hangfire does when the job is due
    private async Task RunAsync(Hangfire.Common.Job job)
    {
        await using var scope = app.App.Services.CreateAsyncScope();
        var args = job.Args.Select(a => a is CancellationToken ? TestContext.Current.CancellationToken : a).ToArray();
        await (Task)job.Method.Invoke(scope.ServiceProvider.GetRequiredService(job.Type), args)!;
    }

    // other tests leave changes in the outbox that the next drain hands to Elsa: only the titles of these workflows count
    private static readonly string[] Titles = ["Two hours passed"];

    private async Task<List<string>> TitlesAsync(Guid userId) => [.. (await app.NotificationsAsync()).Where(n => n.UserId == userId && Titles.Contains(n.Title)).Select(n => n.Title)];
}
