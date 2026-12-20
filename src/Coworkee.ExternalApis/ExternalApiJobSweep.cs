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
/// (a restart of a queue that keeps them in memory). A job counts as left once it did not change for longer than the longest delay plus
/// <see cref="Every"/>; the runner leaves a job alone that another run took meanwhile.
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

    /// <returns>How many jobs were queued again.</returns>
    internal async Task<int> SweepAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var before = clock.GetUtcNow() - options.Value.MaxDelay - Every;
        // of every tenant; the few open rows are compared here, not by the database (SQLite does not compare times)
        var open = await scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>().Set<ExternalApiJob>().IgnoreQueryFilters([CoworkeeDbContext.TenantFilter])
            .AsNoTracking().Where(j => j.Status == ExternalApiJobStatus.Queued || j.Status == ExternalApiJobStatus.Waiting).ToListAsync(cancellationToken);
        var left = open.Where(j => (j.ModifiedAt ?? j.CreatedAt) < before).ToList();
        foreach (var job in left)
        {
            // as who started it, like the send queued it
            using var actor = CurrentUserScope.Begin(new ImpersonatedUser(job.CreatedBy, job.TenantId));
            scope.ServiceProvider.GetRequiredService<IBackgroundJobs>().Enqueue<ExternalApiJobRunner, Guid>(job.Id);
        }

        return left.Count;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Looking for external API jobs that nobody runs failed; it is tried again.")]
    private partial void LogFailed(Exception exception);
}
