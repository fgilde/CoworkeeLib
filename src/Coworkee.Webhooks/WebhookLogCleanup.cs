using Coworkee.Application.Retention;
using Coworkee.BackgroundJobs;

namespace Coworkee.Webhooks;

/// <summary>Deletes old deliveries after <see cref="WebhookOptions.LogRetentionDays"/> in hosts without the Retention module; with it, its nightly job does.</summary>
internal sealed class WebhookLogCleanup(WebhookDeliveryRetention target, IEnumerable<RecurringJobRegistration> jobs, TimeProvider clock, WebhookSettings settings)
    : IRecurringJob
{
    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        var days = (await settings.CurrentAsync(cancellationToken)).LogRetentionDays;
        if (!jobs.Any(j => j.Id == RetentionExtensions.JobId) && days > 0)
        {
            await target.DeleteAsync(clock.GetUtcNow().AddDays(-days), cancellationToken);
        }
    }
}
