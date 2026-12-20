using Coworkee.BackgroundJobs;
using Coworkee.Contracts.ExternalApis;
using Coworkee.Core.Security;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Coworkee.ExternalApis;

/// <summary>
/// Queues jobs again that nobody runs: a job saved as queued whose enqueue failed, or a queued or waiting job whose scheduled run was lost
/// (a restart of a queue that keeps them in memory); a job left running (the process ended during the call) fails, or asks for its status again.
/// A job counts as left once it did not change for longer than the longest delay plus <see cref="Every"/>; the runner claims a job, so a second
/// run of it does nothing.
/// </summary>
internal sealed partial class ExternalApiJobSweep(
    IServiceScopeFactory scopes, TimeProvider clock, IOptions<ExternalApiOptions> options, ILogger<ExternalApiJobSweep> logger) : BackgroundService
{
    internal static readonly TimeSpan Every = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (true)
            {
                try
                {
                    await SweepAsync(stoppingToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    LogFailed(exception);
                }

                await Task.Delay(Every, clock, stoppingToken);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <returns>How many jobs were queued again or failed.</returns>
    internal async Task<int> SweepAsync(CancellationToken cancellationToken)
    {
        var before = clock.GetUtcNow() - options.Value.MaxDelay - Every;
        List<ExternalApiJob> left;
        await using (var scope = scopes.CreateAsyncScope())
        {
            // of every tenant; the few open rows are compared here, not by the database (SQLite does not compare times)
            left = [.. (await scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>().Set<ExternalApiJob>().IgnoreQueryFilters([CoworkeeDbContext.TenantFilter])
                .AsNoTracking().Where(j => j.Status == ExternalApiJobStatus.Queued || j.Status == ExternalApiJobStatus.Waiting || j.Status == ExternalApiJobStatus.Running)
                .ToListAsync(cancellationToken)).Where(j => (j.ModifiedAt ?? j.CreatedAt) < before)];
        }

        foreach (var job in left)
        {
            // as who started it, like the send queued it
            using var actor = CurrentUserScope.Begin(new ImpersonatedUser(job.CreatedBy, job.TenantId));
            await using var scope = scopes.CreateAsyncScope();
            if (job.Status == ExternalApiJobStatus.Running)
            {
                // a run that broke off without a word (the process ended): a status question goes on, a send fails, it may have reached the API
                var db = scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>();
                if (await db.Set<ExternalApiJob>().FirstOrDefaultAsync(j => j.Id == job.Id && j.Status == ExternalApiJobStatus.Running, cancellationToken) is not { } running)
                {
                    continue;
                }

                if (running.ResultId is null)
                {
                    (running.Status, running.Error, running.FinishedAt) = (ExternalApiJobStatus.Failed, "The run broke off (the server stopped?). Send again repeats it.", clock.GetUtcNow());
                    await db.SaveChangesAsync(cancellationToken);
                    continue;
                }

                running.Status = ExternalApiJobStatus.Waiting;
                await db.SaveChangesAsync(cancellationToken);
            }

            scope.ServiceProvider.GetRequiredService<IBackgroundJobs>().Enqueue<ExternalApiJobRunner, Guid>(job.Id);
        }

        return left.Count;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Looking for external API jobs that nobody runs failed; it is tried again.")]
    private partial void LogFailed(Exception exception);
}
