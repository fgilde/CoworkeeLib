using Coworkee.Application.Setup;
using Coworkee.Core.Security;
using Coworkee.Identity.Domain;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Nextended.Core.Attributes;

namespace Coworkee.Webhooks;

/// <summary>
/// An endpoint the app host provisions (<c>Coworkee:Webhooks:Provisioned:{name}</c>), e.g. the sample workflow of its n8n while developing: the migrations
/// keep one endpoint in the system organisation, owned by the user <see cref="Owner"/> there, with these events and this secret. It is found again by its
/// description or by its address without the port (a local run gives n8n another port each start), so a restart updates it instead of adding one;
/// duplicates of it are removed. Switched off by an admin it stays off.
/// </summary>
public sealed class ProvisionedWebhook
{
    public string? Url { get; set; }

    public List<string> Events { get; set; } = [];

    /// <summary>The signing secret (<c>whsec_…</c> or at least 16 characters), shared with the receiver.</summary>
    public string? Secret { get; set; }

    /// <summary>The user name of the owner in the system organisation (n8n's service user): event data is shaped by what this user may read.</summary>
    public string? Owner { get; set; }

    /// <summary>Marks the endpoint: default "{name} (provisioned)".</summary>
    public string? Description { get; set; }
}

/// <summary>Keeps the endpoints of <see cref="WebhookOptions.Provisioned"/> on every migrations run.</summary>
[RegisterAs(typeof(ISeedContributor))]
internal sealed partial class ProvisionedWebhooksSeed(
    CoworkeeDbContext db, IOptions<WebhookOptions> options, WebhookSecrets secrets, WebhookUrlGuard guard, ITenantDirectory tenants,
    ILogger<ProvisionedWebhooksSeed> logger) : ISeedContributor
{
    // after the provisioned API keys, which create the service user that owns the endpoint
    public int Order => 110;

    public SeedTarget Target => SeedTarget.Host;

    public async Task SeedAsync(SeedContext context, CancellationToken cancellationToken)
    {
        if (options.Value.Provisioned.Count == 0 || await tenants.GetSystemTenantIdAsync(cancellationToken) is not { } systemTenant)
        {
            return;
        }

        foreach (var (name, provisioned) in options.Value.Provisioned)
        {
            if (provisioned.Url is not { Length: > 0 } url || !Uri.TryCreate(url, UriKind.Absolute, out var address) || guard.Check(url) is not null
                || provisioned.Events.Count == 0 || provisioned.Secret is not { } secret || !WebhookSignature.IsValidSecret(secret) || string.IsNullOrWhiteSpace(provisioned.Owner))
            {
                LogInvalid(name);
                continue;
            }

            var owner = provisioned.Owner.Trim().ToUpperInvariant();
            var ownerId = await db.Set<User>().IgnoreQueryFilters().Where(u => u.TenantId == systemTenant && u.NormalizedUserName == owner && u.IsActive)
                .Select(u => (Guid?)u.Id).FirstOrDefaultAsync(cancellationToken);
            if (ownerId is null)
            {
                LogNoOwner(name);
                continue;
            }

            var description = provisioned.Description ?? $"{name} (provisioned)";
            var candidates = (await db.Set<WebhookSubscription>().IgnoreQueryFilters().Where(s => s.TenantId == systemTenant).ToListAsync(cancellationToken))
                .Where(s => s.Description == description || SameButPort(s.Url, address))
                .OrderBy(s => s.CreatedAt).ToList();
            var subscription = candidates.FirstOrDefault();
            // duplicates (earlier starts before endpoints were found again): gone with their deliveries, like a delete on the admin page
            foreach (var duplicate in candidates.Skip(1))
            {
                db.Remove(duplicate);
                await db.Set<WebhookDelivery>().Where(d => d.SubscriptionId == duplicate.Id).ExecuteDeleteAsync(cancellationToken);
            }

            if (subscription is null)
            {
                subscription = new WebhookSubscription { TenantId = systemTenant, Url = url, ProtectedSecret = secrets.Protect(secret), OwnerId = ownerId.Value };
                db.Add(subscription);
            }
            else if (!Holds(subscription, secret))
            {
                subscription.ProtectedSecret = secrets.Protect(secret);
                (subscription.PreviousProtectedSecret, subscription.PreviousSecretUntil) = (null, null);
            }

            subscription.Url = url;
            subscription.OwnerId = ownerId.Value;
            subscription.Events = [.. provisioned.Events];
            subscription.Description = description;
        }
    }

    // a secret that cannot be read (another key ring, a damaged row) is replaced as well
    private bool Holds(WebhookSubscription subscription, string secret)
    {
        try
        {
            return secrets.Unprotect(subscription.ProtectedSecret) == secret;
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            return false;
        }
    }

    // a local run gives n8n's proxy another port on each start
    private static bool SameButPort(string url, Uri address) =>
        Uri.TryCreate(url, UriKind.Absolute, out var other) && other.Scheme == address.Scheme
        && string.Equals(other.Host, address.Host, StringComparison.OrdinalIgnoreCase) && other.AbsolutePath == address.AbsolutePath;

    [LoggerMessage(Level = LogLevel.Warning, Message = "Provisioned webhook {Name} skipped: it needs an allowed URL, events, a secret and an owner")]
    private partial void LogInvalid(string name);

    [LoggerMessage(Level = LogLevel.Information, Message = "Provisioned webhook {Name} skipped: its owner does not exist (yet) in the system organisation")]
    private partial void LogNoOwner(string name);
}
