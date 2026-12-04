using Coworkee.Application.Setup;
using Coworkee.Identity.Domain;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Nextended.Core.Attributes;

namespace Coworkee.Webhooks;

/// <summary>
/// An endpoint the app host provisions (<c>Coworkee:Webhooks:Provisioned:{name}</c>), e.g. the sample workflow of its n8n while developing: the migrations
/// keep an endpoint with <see cref="Url"/> in the tenant of <see cref="OwnerEmail"/>, owned by that user, with these events and this secret.
/// Switched off by an admin it stays off; the events and the secret follow the configuration.
/// </summary>
public sealed class ProvisionedWebhook
{
    public string? Url { get; set; }

    public List<string> Events { get; set; } = [];

    /// <summary>The signing secret (<c>whsec_…</c> or at least 16 characters), shared with the receiver.</summary>
    public string? Secret { get; set; }

    /// <summary>The owner: event data is shaped by what this user may read.</summary>
    public string? OwnerEmail { get; set; }

    public string? Description { get; set; }
}

/// <summary>Keeps the endpoints of <see cref="WebhookOptions.Provisioned"/> on every migrations run.</summary>
[RegisterAs(typeof(ISeedContributor))]
internal sealed partial class ProvisionedWebhooksSeed(
    CoworkeeDbContext db, IOptions<WebhookOptions> options, WebhookSecrets secrets, WebhookUrlGuard guard, ILogger<ProvisionedWebhooksSeed> logger) : ISeedContributor
{
    // after the identity seed and the users it adds
    public int Order => 100;

    public SeedTarget Target => SeedTarget.Host;

    public async Task SeedAsync(SeedContext context, CancellationToken cancellationToken)
    {
        foreach (var (name, provisioned) in options.Value.Provisioned)
        {
            if (provisioned.Url is not { Length: > 0 } url || guard.Check(url) is not null || provisioned.Events.Count == 0
                || provisioned.Secret is not { } secret || !WebhookSignature.IsValidSecret(secret) || string.IsNullOrWhiteSpace(provisioned.OwnerEmail))
            {
                LogInvalid(name);
                continue;
            }

            var email = provisioned.OwnerEmail.Trim().ToUpperInvariant();
            var owner = await db.Set<User>().IgnoreQueryFilters().Where(u => u.NormalizedEmail == email && u.IsActive)
                .Select(u => new { u.Id, u.TenantId }).FirstOrDefaultAsync(cancellationToken);
            if (owner is null)
            {
                LogNoOwner(name);
                continue;
            }

            var subscription = await db.Set<WebhookSubscription>().IgnoreQueryFilters()
                .FirstOrDefaultAsync(s => s.TenantId == owner.TenantId && s.Url == url, cancellationToken);
            if (subscription is null)
            {
                subscription = new WebhookSubscription { TenantId = owner.TenantId, Url = url, ProtectedSecret = secrets.Protect(secret), OwnerId = owner.Id };
                db.Add(subscription);
            }
            else if (secrets.Unprotect(subscription.ProtectedSecret) != secret)
            {
                subscription.ProtectedSecret = secrets.Protect(secret);
                (subscription.PreviousProtectedSecret, subscription.PreviousSecretUntil) = (null, null);
            }

            subscription.Events = [.. provisioned.Events];
            subscription.Description = provisioned.Description ?? subscription.Description ?? name;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Provisioned webhook {Name} skipped: it needs an allowed URL, events, a secret and an owner email")]
    private partial void LogInvalid(string name);

    [LoggerMessage(Level = LogLevel.Information, Message = "Provisioned webhook {Name} skipped: its owner does not exist (yet)")]
    private partial void LogNoOwner(string name);
}
