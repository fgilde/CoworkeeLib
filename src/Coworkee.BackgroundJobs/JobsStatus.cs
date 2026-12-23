using Coworkee.Application.Status;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Settings;
using Coworkee.Core.Results;
using Hangfire;
using Hangfire.States;
using Hangfire.Storage;
using Microsoft.Extensions.Options;

namespace Coworkee.BackgroundJobs;

internal sealed class JobsStatus(JobStorage storage, IBackgroundJobClient jobs, IOptions<BackgroundJobOptions> options) : ISystemStatusActions
{
    public const string Retry = "jobs-retry";
    public const string Delete = "jobs-delete";
    private const int LastFailures = 5;
    private const int Page = 500;

    public string Section => "jobs";

    public Task<SystemStatusSection> GetAsync(CancellationToken cancellationToken)
    {
        var monitoring = storage.GetMonitoringApi();
        var statistics = monitoring.GetStatistics();
        var failures = monitoring.FailedJobs(0, LastFailures)
            .Select(job => new SystemStatusProblem(
                job.Value.Job is { } run ? $"{run.Type.Name}.{run.Method.Name}" : job.Key, job.Value.ExceptionMessage ?? job.Value.Reason ?? string.Empty,
                job.Value.FailedAt is { } at ? new DateTimeOffset(DateTime.SpecifyKind(at, DateTimeKind.Utc)) : null, job.Key))
            .ToList();
        return Task.FromResult(new SystemStatusSection("jobs", "Background jobs",
        [
            new("Failed", statistics.Failed.ToString(), statistics.Failed == 0 ? SystemStatusLevel.Ok : SystemStatusLevel.Error),
            new("Scheduled", statistics.Scheduled.ToString()),
            new("Enqueued", statistics.Enqueued.ToString()),
            new("Processing", statistics.Processing.ToString()),
            new("Servers", statistics.Servers.ToString(), statistics.Servers == 0 ? SystemStatusLevel.Warning : SystemStatusLevel.Ok),
        ],
        failures, Order: 2, Link: options.Value.DashboardPath, ExternalLink: true,
        Actions: statistics.Failed == 0 ? null
            : [new(Retry, "Retry", "Retry all failed jobs", (int)statistics.Failed), new(Delete, "Delete", "Delete all failed jobs", (int)statistics.Failed, Destructive: true)]));
    }

    // Hangfire's own state changes (Requeue: enqueued again; Delete: into the deleted list, which expires), never its tables directly
    public Task<Result<int>> RunAsync(string action, string? key, CancellationToken cancellationToken)
    {
        if (action is not (Retry or Delete))
        {
            return Task.FromResult<Result<int>>(Error.NotFound("system_status.action", "The status section has no such action."));
        }

        Func<string, bool> run = action == Retry ? id => jobs.Requeue(id, FailedState.StateName) : id => jobs.Delete(id, FailedState.StateName);
        if (key is not null)
        {
            return Task.FromResult(run(key) ? Result<int>.Success(1) : (Result<int>)Error.NotFound("system_status.item", "The job is gone or no longer failed."));
        }

        // every failed job as of now, page by page (each one leaves the failed list, so the first page again)
        var monitoring = storage.GetMonitoringApi();
        var changed = 0;
        for (var ids = Failed(monitoring); ids.Count > 0 && !cancellationToken.IsCancellationRequested; ids = Failed(monitoring))
        {
            var before = changed;
            changed += ids.Count(run);
            if (changed == before)
            {
                break;
            }
        }

        return Task.FromResult(Result<int>.Success(changed));
    }

    private static List<string> Failed(IMonitoringApi monitoring) => [.. monitoring.FailedJobs(0, Page).Select(j => j.Key)];
}
