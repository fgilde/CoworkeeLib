using System.Net;
using Coworkee.Core.Security;
using Hangfire;
using Hangfire.Storage;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.BackgroundJobs.Tests;

public sealed class BackgroundJobTests(JobsApp app)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Enqueued_job_runs_with_captured_actor()
    {
        var (user, tenant, marker) = (Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.NewGuid().ToString());

        EnqueueAs<RecordingJob>(user, tenant, marker);

        await Eventually(() => RecordingJob.Calls.Any(c => c.Value == marker));
        RecordingJob.Calls.Single(c => c.Value == marker).ShouldBe((marker, user, tenant));
    }

    [Fact]
    public async Task A_job_enqueued_while_signed_in_as_another_user_names_the_impersonator_in_the_audit_trail()
    {
        var setup = await app.SetupAsync();
        var (user, impersonator, name) = (Guid.CreateVersion7(), Guid.CreateVersion7(), "Group " + Guid.NewGuid());
        using (CurrentUserScope.Begin(new ImpersonatedUser(user, setup.TenantId, impersonator)))
        using (var scope = app.App.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<IBackgroundJobs>().Enqueue<GroupCreatingJob, string>(name);
        }

        await Eventually(() => GroupCreatingJob.Created.Contains(name));
        using var nobody = CurrentUserScope.Begin(new ImpersonatedUser(null, null));
        await using var read = app.App.Services.CreateAsyncScope();
        var entry = await read.ServiceProvider.GetRequiredService<JobsTestDbContext>().Set<Coworkee.Infrastructure.Auditing.AuditEntry>().IgnoreQueryFilters()
            .Where(e => e.ActorId == user).Select(e => new { e.EntityType, e.ImpersonatorId }).SingleAsync(Ct);
        entry.ImpersonatorId.ShouldBe(impersonator);
    }

    [Fact]
    public async Task Job_runs_in_requested_queue()
    {
        var marker = Guid.NewGuid().ToString();

        var id = EnqueueAs<RecordingJob>(Guid.CreateVersion7(), Guid.CreateVersion7(), marker, "mail");

        await Eventually(() => RecordingJob.Calls.Any(c => c.Value == marker));
        var details = app.App.Services.GetRequiredService<JobStorage>().GetMonitoringApi().JobDetails(id);
        details.Job.Queue.ShouldBe("mail");
    }

    [Fact]
    public async Task Scheduled_job_runs_later_with_captured_actor_in_its_queue()
    {
        var (user, tenant, marker) = (Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.NewGuid().ToString());
        string id;
        using (CurrentUserScope.Begin(new ImpersonatedUser(user, tenant)))
        using (var scope = app.App.Services.CreateScope())
        {
            id = scope.ServiceProvider.GetRequiredService<IBackgroundJobs>().Schedule<RecordingJob, string>(marker, TimeSpan.FromSeconds(2), "mail");
        }

        app.App.Services.GetRequiredService<JobStorage>().GetMonitoringApi().JobDetails(id).History.First().StateName.ShouldBe("Scheduled");
        await Eventually(() => RecordingJob.Calls.Any(c => c.Value == marker), TimeSpan.FromSeconds(60));
        RecordingJob.Calls.Single(c => c.Value == marker).ShouldBe((marker, user, tenant));
        app.App.Services.GetRequiredService<JobStorage>().GetMonitoringApi().JobDetails(id).Job.Queue.ShouldBe("mail");
    }

    [Fact]
    public async Task Failing_job_is_retried()
    {
        var marker = Guid.NewGuid().ToString();

        EnqueueAs<FailingOnceJob>(null, null, marker);

        await Eventually(() => FailingOnceJob.Attempts.GetValueOrDefault(marker) >= 2, TimeSpan.FromSeconds(60));
    }

    [Fact]
    public async Task Failed_jobs_are_retried_and_deleted_through_hangfire_from_the_system_status()
    {
        await app.SetupAsync();
        var client = app.App.Services.GetRequiredService<IBackgroundJobClient>();
        var monitoring = app.App.Services.GetRequiredService<JobStorage>().GetMonitoringApi();
        // without retries of its own, else Hangfire's AutomaticRetry turns the failed state into a scheduled retry
        string Failed() => client.Create(Hangfire.Common.Job.FromExpression(() => StatusActionTarget.Run()), new Hangfire.States.FailedState(new InvalidOperationException("boom")));
        var (first, second, third) = (Failed(), Failed(), Failed());
        await using var scope = app.App.Services.CreateAsyncScope();
        var jobs = scope.ServiceProvider.GetServices<Coworkee.Application.Status.ISystemStatusContributor>().OfType<Coworkee.Application.Status.ISystemStatusActions>().Single(s => s.Section == "jobs");

        var section = await jobs.GetAsync(Ct);
        section.Actions.ShouldNotBeNull().Select(a => (a.Id, a.Count >= 3)).ShouldBe([("jobs-retry", true), ("jobs-delete", true)]);
        section.Problems.ShouldNotBeNull().Select(p => p.Key).ShouldContain(third);

        (await jobs.RunAsync("jobs-retry", first, Ct)).Value.ShouldBe(1);
        monitoring.JobDetails(first).History.Select(h => h.StateName).ShouldContain(Hangfire.States.EnqueuedState.StateName);
        (await jobs.RunAsync("jobs-retry", first, Ct)).IsSuccess.ShouldBeFalse(); // no longer failed
        (await jobs.RunAsync("jobs-delete", null, Ct)).Value.ShouldBeGreaterThanOrEqualTo(2);
        monitoring.JobDetails(second).History[0].StateName.ShouldBe(Hangfire.States.DeletedState.StateName);
        monitoring.FailedCount().ShouldBe(0);
        (await jobs.GetAsync(Ct)).Actions.ShouldBeNull();
        (await jobs.RunAsync("jobs-unknown", null, Ct)).IsSuccess.ShouldBeFalse();
    }

    [Fact]
    public async Task Dashboard_requires_jobs_view()
    {
        var setup = await app.SetupAsync();

        (await app.App.GetTestClient().GetAsync("/admin/jobs", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await app.As(Guid.CreateVersion7(), setup.TenantId).GetAsync("/admin/jobs", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await app.As(setup.AdminUserId, setup.TenantId).GetAsync("/admin/jobs", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    private string EnqueueAs<TJob>(Guid? user, Guid? tenant, string args, string queue = "default")
        where TJob : IBackgroundJob<string>
    {
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(user, tenant));
        using var scope = app.App.Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<IBackgroundJobs>().Enqueue<TJob, string>(args, queue);
    }

    [Fact]
    public async Task Recurring_jobs_are_scheduled_and_run_without_a_tenant()
    {
        using var connection = app.App.Services.GetRequiredService<JobStorage>().GetConnection();
        connection.GetRecurringJobs().ShouldContain(j => j.Id == "tests-tick" && j.Cron == "0 0 1 1 *");
        var before = TickJob.Calls.Count;

        app.App.Services.GetRequiredService<IRecurringJobManager>().Trigger("tests-tick");

        await Eventually(() => TickJob.Calls.Count > before);
        TickJob.Calls.ShouldAllBe(tenant => tenant == null);
    }

    private static async Task Eventually(Func<bool> condition, TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(30));
        while (!condition())
        {
            DateTime.UtcNow.ShouldBeLessThan(deadline, "condition not met in time");
            await Task.Delay(200, Ct);
        }
    }
}

public static class StatusActionTarget
{
    [AutomaticRetry(Attempts = 0)]
    public static void Run()
    {
    }
}
