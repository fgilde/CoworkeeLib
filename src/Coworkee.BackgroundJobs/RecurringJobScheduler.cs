using Hangfire;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Coworkee.BackgroundJobs;

/// <summary>
/// Writes the recurring schedules to job storage at start and keeps retrying while the storage is not ready yet: the database does not answer, or
/// its schema is missing because no process with <c>Coworkee:Jobs:RunServer</c> (the one that creates it) has started on it yet.
/// </summary>
internal sealed class RecurringJobScheduler(IServiceProvider services, ILogger<RecurringJobScheduler> logger) : IHostedService
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(5);

    private readonly CancellationTokenSource _stopping = new();
    private bool _failed;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (!TrySchedule())
        {
            _ = RetryAsync(_stopping.Token);
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _stopping.Cancel();
        return Task.CompletedTask;
    }

    private async Task RetryAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            await Task.Delay(RetryDelay, cancellationToken).ContinueWith(_ => { }, TaskScheduler.Default);
            if (!cancellationToken.IsCancellationRequested && TrySchedule())
            {
                return;
            }
        }
    }

    private bool TrySchedule()
    {
        var registrations = services.GetServices<RecurringJobRegistration>().ToList();
        if (registrations.Count == 0)
        {
            return true;
        }

        try
        {
            // a read fails at once when the storage is not ready. AddOrUpdate first takes a distributed lock, and Hangfire.PostgreSql retries a
            // lock insert into a missing table until its 15 s timeout: every attempt held a thread and a connection for 15 s, then reported a lock
            // timeout instead of the missing schema
            using (var connection = services.GetRequiredService<JobStorage>().GetConnection())
            {
                connection.GetAllItemsFromSet("recurring-jobs");
            }

            var manager = services.GetRequiredService<IRecurringJobManager>();
            foreach (var job in registrations)
            {
                job.Schedule(manager, job.Id, job.Cron);
            }

            if (_failed)
            {
                logger.LogInformation("Recurring jobs scheduled.");
            }

            return true;
        }
        catch (Exception exception)
        {
            // a warning once: a process that waits for the job server's schema would fill the log with one every few seconds
            logger.Log(_failed ? LogLevel.Debug : LogLevel.Warning, exception,
                "Recurring jobs could not be scheduled yet (job storage unreachable, or its schema not created yet by a process with Coworkee:Jobs:RunServer); retrying every {Delay} s.",
                RetryDelay.TotalSeconds);
            _failed = true;
            return false;
        }
    }
}
