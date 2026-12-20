using System.Net.Http.Headers;
using System.Text;
using Coworkee.BackgroundJobs;
using Coworkee.Contracts.Webhooks;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.Webhooks;

/// <summary>One attempt of a delivery: sends, logs, schedules the next attempt with exponential backoff and switches failing endpoints off.</summary>
internal sealed class WebhookDeliveryJob(
    CoworkeeDbContext db, WebhookSecrets secrets, IBackgroundJobs jobs, WebhookAdmins admins, TimeProvider clock, WebhookSettings settings, OutgoingRequests outgoing)
    : IBackgroundJob<Guid>
{
    /// <summary>The client of deliveries that may reach public addresses only.</summary>
    public const string HttpClientName = OutgoingRequests.HttpClientName;

    /// <summary>The client of deliveries while private networks are allowed (tests, closed networks).</summary>
    public const string PrivateHttpClientName = OutgoingRequests.PrivateHttpClientName;

    // what applies at this attempt: the settings of WithAdminUI over the code values
    private WebhookOptions Options { get; set; } = null!;

    public async Task ExecuteAsync(Guid deliveryId, CancellationToken cancellationToken)
    {
        if (await db.Set<WebhookDelivery>().FirstOrDefaultAsync(d => d.Id == deliveryId && d.Status == WebhookDeliveryStatus.Pending, cancellationToken) is not { } delivery)
        {
            return;
        }

        var subscription = await db.Set<WebhookSubscription>().FirstOrDefaultAsync(s => s.Id == delivery.SubscriptionId, cancellationToken);
        if (subscription is null || (!subscription.IsActive && delivery.EventType != WebhookEventTypes.Test))
        {
            delivery.Status = WebhookDeliveryStatus.Failed;
            delivery.Error = subscription is null ? "The endpoint was deleted." : "The endpoint is switched off.";
            await db.SaveChangesAsync(cancellationToken);
            return;
        }

        Options = await settings.CurrentAsync(cancellationToken);
        var now = clock.GetUtcNow();
        delivery.Attempts++;
        delivery.LastAttemptAt = now;
        delivery.NextAttemptAt = null;
        if (await SendAsync(subscription, delivery, now, cancellationToken))
        {
            delivery.Status = WebhookDeliveryStatus.Succeeded;
            subscription.ConsecutiveFailures = 0;
        }
        else if (delivery.Attempts < Options.MaxAttempts)
        {
            var delay = WebhookBackoff.Delay(delivery.Attempts, Options);
            delivery.NextAttemptAt = now + delay;
            await db.SaveChangesAsync(cancellationToken);
            jobs.Schedule<WebhookDeliveryJob, Guid>(delivery.Id, delay);
            return;
        }
        else
        {
            delivery.Status = WebhookDeliveryStatus.Failed;
            await CountFailureAsync(subscription, now, cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task CountFailureAsync(WebhookSubscription subscription, DateTimeOffset now, CancellationToken cancellationToken)
    {
        subscription.ConsecutiveFailures++;
        if (subscription.IsActive && subscription.ConsecutiveFailures >= Options.DisableAfterFailures)
        {
            subscription.IsActive = false;
            subscription.DisabledAt = now;
            await admins.NotifyDisabledAsync(subscription, cancellationToken);
        }
    }

    // during the grace period after a rotation both secrets sign, space separated as Standard Webhooks allows
    private string Signatures(WebhookSubscription subscription, string id, long timestamp, string payload, DateTimeOffset now)
    {
        var current = WebhookSignature.Sign(secrets.Unprotect(subscription.ProtectedSecret), id, timestamp, payload);
        return subscription is { PreviousProtectedSecret: { } previous, PreviousSecretUntil: { } until } && until > now
            ? $"{current} {WebhookSignature.Sign(secrets.Unprotect(previous), id, timestamp, payload)}"
            : current;
    }

    private async Task<bool> SendAsync(WebhookSubscription subscription, WebhookDelivery delivery, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var id = delivery.EventId.ToString();
        var timestamp = now.ToUnixTimeSeconds();
        using var request = new HttpRequestMessage(HttpMethod.Post, subscription.Url) { Content = new StringContent(delivery.Payload, Encoding.UTF8, "application/json") };
        request.Headers.Add(WebhookSignature.IdHeader, id);
        request.Headers.Add(WebhookSignature.TimestampHeader, timestamp.ToString(System.Globalization.CultureInfo.InvariantCulture));
        request.Headers.Add(WebhookSignature.SignatureHeader, Signatures(subscription, id, timestamp, delivery.Payload, now));
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("Coworkee-Webhooks", "1"));
        // the signature is the only secret in the request; it is masked so the log cannot be replayed
        var headers = OutgoingRequests.Headers(request.Headers).Select(h => h.Key == WebhookSignature.SignatureHeader ? KeyValuePair.Create(h.Key, "v1,***") : h);
        delivery.Request = OutgoingRequests.Log($"POST {subscription.Url}", headers, delivery.Payload, Options.LogBodyLimit);
        var response = await outgoing.SendAsync(request, Options, Options.LogBodyLimit, cancellationToken);
        delivery.ResponseStatus = response.Status;
        delivery.Response = response.Status is { } status ? OutgoingRequests.Log($"HTTP {status}", response.Headers, response.Body, Options.LogBodyLimit) : null;
        delivery.Error = response.Error;
        delivery.DurationMs = response.DurationMs;
        return response.IsSuccess;
    }
}
