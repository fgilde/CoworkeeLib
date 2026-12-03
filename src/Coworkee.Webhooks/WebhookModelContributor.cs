using Coworkee.Infrastructure.Auditing;
using Coworkee.Infrastructure.Persistence;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Coworkee.Webhooks;

internal sealed class WebhookModelContributor : IModelContributor
{
    public void Apply(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<WebhookSubscription>(subscription =>
        {
            subscription.ToTable("WebhookSubscriptions", "cw");
            subscription.Property(s => s.Url).HasMaxLength(WebhookLimits.Url);
            subscription.Property(s => s.Description).HasMaxLength(500);
            subscription.Property(s => s.ProtectedSecret).HasMaxLength(1000).IsNotAudited();
            subscription.Property(s => s.PreviousProtectedSecret).HasMaxLength(1000).IsNotAudited();
            subscription.Property(s => s.Filters).HasConversion(
                    filters => JsonSerializer.Serialize(filters, (JsonSerializerOptions?)null),
                    json => new Dictionary<string, string>(JsonSerializer.Deserialize<Dictionary<string, string>>(json, (JsonSerializerOptions?)null) ?? new(), StringComparer.OrdinalIgnoreCase),
                    new ValueComparer<Dictionary<string, string>>(
                        (a, b) => JsonSerializer.Serialize(a, (JsonSerializerOptions?)null) == JsonSerializer.Serialize(b, (JsonSerializerOptions?)null),
                        filters => JsonSerializer.Serialize(filters, (JsonSerializerOptions?)null).GetHashCode(StringComparison.Ordinal),
                        filters => new Dictionary<string, string>(filters, StringComparer.OrdinalIgnoreCase)));
            subscription.Property(s => s.FilterMode).HasConversion<string>().HasMaxLength(20);
            subscription.HasIndex(s => new { s.TenantId, s.IsActive });
        });
        modelBuilder.Entity<WebhookDelivery>(delivery =>
        {
            delivery.ToTable("WebhookDeliveries", "cw");
            delivery.Property(d => d.EventType).HasMaxLength(WebhookLimits.EventType);
            delivery.Property(d => d.Status).HasConversion<string>().HasMaxLength(20);
            delivery.Property(d => d.Error).HasMaxLength(2000);
            delivery.HasIndex(d => new { d.TenantId, d.SubscriptionId, d.CreatedAt });
            delivery.HasIndex(d => new { d.SubscriptionId, d.EventId });
        });
    }
}
