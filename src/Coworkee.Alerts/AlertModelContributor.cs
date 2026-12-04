using Coworkee.Infrastructure.Auditing;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.Alerts;

internal sealed class AlertModelContributor : IModelContributor
{
    public void Apply(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AlertRule>(rule =>
        {
            rule.ToTable("AlertRules", "cw");
            rule.Property(r => r.Name).HasMaxLength(AlertLimits.Name);
            rule.Property(r => r.Description).HasMaxLength(AlertLimits.Text);
            rule.Property(r => r.EntitySet).HasMaxLength(AlertLimits.Field);
            rule.Property(r => r.Filter).HasMaxLength(AlertLimits.Filter);
            rule.Property(r => r.Condition).HasConversion<string>().HasMaxLength(20);
            rule.Property(r => r.Severity).HasConversion<string>().HasMaxLength(20);
            rule.Property(r => r.DateField).HasMaxLength(AlertLimits.Field);
            rule.Property(r => r.EmptyField).HasMaxLength(AlertLimits.Field);
            rule.Property(r => r.LabelField).HasMaxLength(AlertLimits.Field);
            // ticks: SQL Server's time cannot hold a period of days
            rule.Property(r => r.Period).HasConversion<long?>();
            rule.Property(r => r.Amount).HasPrecision(18, 4);
            rule.Property(r => r.NotificationType).HasMaxLength(100);
            rule.Property(r => r.Link).HasMaxLength(AlertLimits.Text);
            rule.Property(r => r.Signal).HasMaxLength(AlertLimits.Field);
            // what every check writes is no change anyone made
            rule.Property(r => r.LastRunAt).IsNotAudited();
            rule.Property(r => r.NextRunAt).IsNotAudited();
            rule.Property(r => r.LastMatched).IsNotAudited();
            rule.Property(r => r.Truncated).IsNotAudited();
            rule.Property(r => r.LastError).HasMaxLength(AlertLimits.Text).IsNotAudited();
            rule.HasIndex(r => r.TenantId);
            rule.HasIndex(r => new { r.IsActive, r.NextRunAt });
        });
        modelBuilder.Entity<AlertOccurrence>(occurrence =>
        {
            occurrence.ToTable("AlertOccurrences", "cw");
            occurrence.Ignore(o => o.DomainEvents);
            occurrence.Property(o => o.EntitySet).HasMaxLength(AlertLimits.Field);
            occurrence.Property(o => o.Label).HasMaxLength(AlertLimits.Text);
            occurrence.Property(o => o.Value).HasMaxLength(AlertLimits.Text);
            occurrence.Property(o => o.Previous).HasMaxLength(AlertLimits.Text);
            occurrence.HasOne<AlertRule>().WithMany().HasForeignKey(o => o.RuleId).OnDelete(DeleteBehavior.Cascade);
            // one open alert per rule and row, also when two instances find the same change
            occurrence.HasIndex(o => new { o.RuleId, o.EntityId }).IsUnique().HasFilter("\"ClearedAt\" IS NULL");
            occurrence.HasIndex(o => new { o.TenantId, o.ClearedAt, o.RaisedAt });
        });
    }
}
